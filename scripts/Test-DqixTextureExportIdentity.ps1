<#
.SYNOPSIS
Pins texture export semantics when the same assets are driven by shared identity
instead of by catalog row position.
.DESCRIPTION
Builds two synthetic catalogs that describe the same assets differently: the
second shuffles row order and adds an unrelated asset that is never selected.
Both exports are driven by identity (AssetId), and every exported PNG must stay
byte-identical to its native source, the exported asset rows must agree, the
occurrence mapping must be preserved, and a distinct identity with identical
bytes must stay a distinct export rather than being merged by content.

Nothing here reads a ROM or a prepared workspace. Artifacts stay under
TEST_IDENTITY\run-<guid>.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if (-not $TestRoot) { $TestRoot = Get-DqixTestRoot 'tei'; $ownTestRoot = $true }
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureExport' -as [type])) {
    if ('DqixTextureCatalog' -as [type]) { throw 'Run identity tests in a fresh PowerShell process (catalog and export are compiled together).' }
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureExport.cs'))
}
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run-' + [Guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}; throw $failure }
$checks = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition) {
    if (-not $condition) { throw "FAIL: $name (artifacts: $run)" }
    $checks.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function New-Png([string]$path, [Drawing.Color]$color) {
    $bitmap = New-Object Drawing.Bitmap(2, 3)
    try {
        for ($y = 0; $y -lt 3; $y++) { for ($x = 0; $x -lt 2; $x++) { $bitmap.SetPixel($x, $y, $color) } }
        $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
}
function New-Catalog([string]$name) {
    $root = Join-Path $run $name
    foreach ($dir in @((Join-Path $root 'manifests'), (Join-Path $root 'textures'), (Join-Path $root 'sources'))) {
        [IO.Directory]::CreateDirectory($dir) | Out-Null
    }
    return $root
}
# Two catalogs of the same three assets. The second lists them in a different
# order and carries an extra asset the selection never names.
$first = New-Catalog 'identity-a'
$second = New-Catalog 'identity-b'
$pngOne = Join-Path $first 'textures\one.png'
$pngTwo = Join-Path $first 'textures\two.png'
$pngTwin = Join-Path $first 'textures\twin.png'
New-Png $pngOne ([Drawing.Color]::FromArgb(255, 10, 20, 30))
New-Png $pngTwo ([Drawing.Color]::FromArgb(255, 200, 100, 50))
[IO.File]::Copy($pngOne, $pngTwin)
[IO.File]::Copy($pngOne, (Join-Path $second 'textures\one.png'))
[IO.File]::Copy($pngTwo, (Join-Path $second 'textures\two.png'))
[IO.File]::Copy($pngTwin, (Join-Path $second 'textures\twin.png'))
$pngExtra = Join-Path $second 'textures\extra.png'
New-Png $pngExtra ([Drawing.Color]::FromArgb(255, 1, 2, 3))
$source = Join-Path $first 'sources\original.bin'
[IO.File]::WriteAllBytes($source, [byte[]]@(7, 7, 7, 7, 7))
$sourceHash = (Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant()
function New-Asset([string]$catalog, [string]$id, [string]$png, [string]$texture, [int]$occurrences) {
    return [pscustomobject]@{
        AssetId = $id; Path = '..\textures\' + $texture; Width = '2'; Height = '3'
        PixelHash = [DqixTextureCatalog]::Read($png).Hash; Category = 'UI'; SourceTexture = 'CON:<bad>?'
        SourcePath = $source; SourceSHA256 = $sourceHash; OccurrenceCount = [string]$occurrences
    }
}
function New-Occurrence([string]$id, [string]$texture, [string]$alias) {
    return [pscustomobject]@{
        AssetId = $id; Path = '..\textures\' + $texture; CanonicalPath = '..\textures\' + $texture
        SourcePath = $source; SourceSHA256 = $sourceHash; Source = $alias; OriginalId = $alias
    }
}
$assetsA = @(
    (New-Asset $first 'tex:one' $pngOne 'one.png' 2),
    (New-Asset $first 'tex:two' $pngTwo 'two.png' 1),
    (New-Asset $first 'tex:twin' $pngTwin 'twin.png' 1)
)
$occurrencesA = @(
    (New-Occurrence 'tex:one' 'one.png' 'alias-one'),
    (New-Occurrence 'tex:one' 'one.png' 'alias-two'),
    (New-Occurrence 'tex:two' 'two.png' 'alias-three'),
    (New-Occurrence 'tex:twin' 'twin.png' 'alias-four')
)
$assetsB = @(
    (New-Asset $second 'tex:extra' $pngExtra 'extra.png' 1),
    (New-Asset $second 'tex:twin' $pngTwin 'twin.png' 1),
    (New-Asset $second 'tex:two' $pngTwo 'two.png' 1),
    (New-Asset $second 'tex:one' $pngOne 'one.png' 2)
)
$occurrencesB = @(
    (New-Occurrence 'tex:extra' 'extra.png' 'alias-extra'),
    (New-Occurrence 'tex:twin' 'twin.png' 'alias-four'),
    (New-Occurrence 'tex:two' 'two.png' 'alias-three'),
    (New-Occurrence 'tex:one' 'one.png' 'alias-two'),
    (New-Occurrence 'tex:one' 'one.png' 'alias-one')
)
function Save-Catalog([string]$catalog, $assets, $occurrences) {
    $manifest = Join-Path $catalog 'manifests'
    $assets | Export-Csv -LiteralPath (Join-Path $manifest 'assets.csv') -NoTypeInformation -Encoding UTF8
    $occurrences | Export-Csv -LiteralPath (Join-Path $manifest 'occurrences.csv') -NoTypeInformation -Encoding UTF8
    return $manifest
}
$manifestA = Save-Catalog $first $assetsA $occurrencesA
$manifestB = Save-Catalog $second $assetsB $occurrencesB
foreach ($name in @('export-a', 'export-b', 'export-dup', 'export-unknown', 'export-stale')) {
    [IO.Directory]::CreateDirectory((Join-Path $run $name)) | Out-Null
}
$identitySelection = @('tex:two', 'tex:one', 'tex:twin')
$exportA = [DqixTextureExport]::Export($assetsA, $occurrencesA, $manifestA, $identitySelection, (Join-Path $run 'export-a'), $null, $null)
$exportB = [DqixTextureExport]::Export($assetsB, $occurrencesB, $manifestB, $identitySelection, (Join-Path $run 'export-b'), $null, $null)
Assert 'identity selection exports every named asset once' ($exportA.AssetCount -eq 3 -and $exportB.AssetCount -eq 3)
Assert 'the unselected extra asset is not exported' (@(Get-ChildItem (Join-Path $exportA.OutputDirectory 'textures') -Filter '*.png').Count -eq 3)
$rowsA = @(Import-Csv (Join-Path $exportA.OutputDirectory 'assets.csv'))
$rowsB = @(Import-Csv (Join-Path $exportB.OutputDirectory 'assets.csv'))
Assert 'both catalogs export the same identities' ((@($rowsA | Select-Object -ExpandProperty AssetId) -join '|') -ceq (@($rowsB | Select-Object -ExpandProperty AssetId) -join '|'))
$idsA = @($rowsA | Select-Object -ExpandProperty AssetId)
Assert 'export order is deterministic across catalog row orders' (($idsA -join '|') -ceq (@($rowsB | Select-Object -ExpandProperty AssetId) -join '|'))
Assert 'every named identity appears exactly once' (@($idsA | Sort-Object -Unique).Count -eq 3 -and $idsA.Count -eq 3)
# Every exported byte must equal its native source: identity is not a re-encode.
foreach ($row in $rowsA) {
    $native = if ($row.AssetId -ceq 'tex:one') { $pngOne } elseif ($row.AssetId -ceq 'tex:two') { $pngTwo } else { $pngTwin }
    $copy = Join-Path $exportA.OutputDirectory $row.CanonicalPath
    Assert "byte-exact export for $($row.AssetId)" ((Get-FileHash -LiteralPath $copy).Hash -ceq (Get-FileHash -LiteralPath $native).Hash)
    Assert "decoded pixels equal for $($row.AssetId)" ([DqixTextureCatalog]::Equal([DqixTextureCatalog]::Read($native), [DqixTextureCatalog]::Read($copy)))
}
foreach ($row in $rowsA) {
    $mirror = @($rowsB | Where-Object AssetId -CEQ $row.AssetId)[0]
    $left = Join-Path $exportA.OutputDirectory $row.CanonicalPath
    $right = Join-Path $exportB.OutputDirectory $mirror.CanonicalPath
    Assert "shuffled catalog yields the same bytes for $($row.AssetId)" ((Get-FileHash -LiteralPath $left).Hash -ceq (Get-FileHash -LiteralPath $right).Hash)
    Assert "shuffled catalog keeps the portable path for $($row.AssetId)" ($row.CanonicalPath -ceq $mirror.CanonicalPath -and -not [IO.Path]::IsPathRooted($row.CanonicalPath))
}
Assert 'occurrence mapping is preserved for both catalogs' ($exportA.OccurrenceCount -eq 4 -and $exportB.OccurrenceCount -eq 4)
$occA = @(Import-Csv (Join-Path $exportA.OutputDirectory 'occurrences.csv'))
$occB = @(Import-Csv (Join-Path $exportB.OutputDirectory 'occurrences.csv'))
Assert 'every alias survives identity selection' (((@($occA | Select-Object -ExpandProperty OriginalId) | Sort-Object) -join '|') -ceq 'alias-four|alias-one|alias-three|alias-two')
Assert 'alias rows carry identical source metadata' (((@($occA | Select-Object -ExpandProperty SourceSHA256) | Sort-Object -Unique) -join '|') -ceq $sourceHash)
Assert 'aliases exist once in the shuffled catalog too' (((@($occB | Select-Object -ExpandProperty OriginalId) | Sort-Object) -join '|') -ceq ((@($occA | Select-Object -ExpandProperty OriginalId) | Sort-Object) -join '|'))
$proofA = Get-Content (Join-Path $exportA.OutputDirectory 'verification.json') -Raw | ConvertFrom-Json
$proofB = Get-Content (Join-Path $exportB.OutputDirectory 'verification.json') -Raw | ConvertFrom-Json
Assert 'both exports verify every asset' ($proofA.Completed -and $proofB.Completed -and @($proofA.Verification).Count -eq 3 -and @($proofB.Verification).Count -eq 3)
$reportA = Get-Content (Join-Path $exportA.OutputDirectory 'export-report.json') -Raw | ConvertFrom-Json
$reportB = Get-Content (Join-Path $exportB.OutputDirectory 'export-report.json') -Raw | ConvertFrom-Json
Assert 'each export pins its own manifest hashes' ($reportA.ManifestSHA256.'assets.csv' -ceq (Get-FileHash (Join-Path $manifestA 'assets.csv')).Hash.ToLowerInvariant() -and $reportB.ManifestSHA256.'assets.csv' -ceq (Get-FileHash (Join-Path $manifestB 'assets.csv')).Hash.ToLowerInvariant())
Assert 'the two catalogs are genuinely different bytes' ($reportA.ManifestSHA256.'assets.csv' -cne $reportB.ManifestSHA256.'assets.csv')
# A distinct identity whose bytes match another asset stays distinct: identity is
# preserved, content is never used to merge two native assets.
$twinRow = @($rowsA | Where-Object AssetId -CEQ 'tex:twin')[0]
$oneRow = @($rowsA | Where-Object AssetId -CEQ 'tex:one')[0]
Assert 'identical bytes keep separate identities and paths' ($twinRow.AssetId -cne $oneRow.AssetId -and $twinRow.CanonicalPath -cne $oneRow.CanonicalPath)
Assert 'identical bytes both trace back to the same native content' ((Get-FileHash (Join-Path $exportA.OutputDirectory $twinRow.CanonicalPath)).Hash -ceq (Get-FileHash (Join-Path $exportA.OutputDirectory $oneRow.CanonicalPath)).Hash)
# Duplicate identity in the selection collapses to one asset, all aliases still export.
$duplicate = [DqixTextureExport]::Export($assetsA, $occurrencesA, $manifestA, @('tex:two', 'tex:two', 'tex:one'), (Join-Path $run 'export-dup'), $null, $null)
Assert 'a repeated identity exports one asset' ($duplicate.AssetCount -eq 2)
Assert 'a repeated identity keeps its aliases' ($duplicate.OccurrenceCount -eq 3)
# An unknown identity still refuses instead of exporting a neighbour.
$refused = $false
try { [void][DqixTextureExport]::Export($assetsA, $occurrencesA, $manifestA, @('tex:twin', 'tex:absent'), (Join-Path $run 'export-unknown'), $null, $null) } catch { $refused = $_.Exception.Message -match 'Unknown or invalid' }
Assert 'an unknown identity is refused with the export message' $refused
$failedRoot = Join-Path $run 'export-unknown'
$failedChildren = @(Get-ChildItem -LiteralPath $failedRoot -Directory)
Assert 'a refused identity leaves a scoped marked incomplete export' ($failedChildren.Count -eq 1 -and (Test-Path (Join-Path $failedChildren[0].FullName 'export-report.json')))
$failedReport = Get-Content (Join-Path $failedChildren[0].FullName 'export-report.json') -Raw | ConvertFrom-Json
Assert 'the refused export never claims completion' (-not $failedReport.Completed)
# A stale pixel hash refuses even when the identity resolves, so identity cannot
# bypass the manifest check.
$staleAssets = @($assetsA | ForEach-Object { $row = $_.PSObject.Copy(); if ($row.AssetId -ceq 'tex:one') { $row.PixelHash = ('0' * 64) }; $row })
$staleManifest = Join-Path $first 'manifests-stale'
[IO.Directory]::CreateDirectory($staleManifest) | Out-Null
$staleAssets | Export-Csv -LiteralPath (Join-Path $staleManifest 'assets.csv') -NoTypeInformation -Encoding UTF8
$occurrencesA | Export-Csv -LiteralPath (Join-Path $staleManifest 'occurrences.csv') -NoTypeInformation -Encoding UTF8
$staleRefused = $false
try { [void][DqixTextureExport]::Export($staleAssets, $occurrencesA, $staleManifest, @('tex:one'), (Join-Path $run 'export-stale'), $null, $null) } catch { $staleRefused = $_.Exception.Message -match 'Stale decoded pixel hash' }
Assert 'a stale pixel hash refuses the identity export' $staleRefused
Write-Host "$($checks.Count) identity export assertions passed. Artifacts: $run"
if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}
