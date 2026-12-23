<#
.SYNOPSIS
Measures bulk identity export on a synthetic catalog and pins its invariants.
.DESCRIPTION
Exports 256 synthetic assets twice, by identity, and records the measured cost of
each run in a receipt. The assertions are invariants, not a fixed stopwatch: every
exported PNG must be byte-identical to its source, names must be identical across
runs, verification must cover every asset, and the whole run must stay under a
generous pathological ceiling. The numbers go into the receipt so a later change
can be compared instead of claimed.

ROM-free. Artifacts stay under TEST_THROUGHPUT\run-<guid>.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if (-not $TestRoot) { $TestRoot = Get-DqixTestRoot 'tp'; $ownTestRoot = $true }
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureExport' -as [type])) {
    if ('DqixTextureCatalog' -as [type]) { throw 'Run throughput tests in a fresh PowerShell process (catalog and export are compiled together).' }
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureExport.cs'))
}
$assetCount = 256
$ceilingSeconds = 120.0
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run-' + [Guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}; throw $failure }
$manifests = Join-Path $run 'catalog\manifests'
$textures = Join-Path $run 'catalog\textures'
$sources = Join-Path $run 'catalog\sources'
foreach ($dir in @($manifests, $textures, $sources, (Join-Path $run 'export-1'), (Join-Path $run 'export-2'))) {
    [IO.Directory]::CreateDirectory($dir) | Out-Null
}
$checks = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition) {
    if (-not $condition) { throw "FAIL: $name (artifacts: $run)" }
    $checks.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
$sourceFile = Join-Path $sources 'original.bin'
[IO.File]::WriteAllBytes($sourceFile, [byte[]]@(3, 1, 4, 1, 5, 9))
$sourceHash = (Get-FileHash -LiteralPath $sourceFile).Hash.ToLowerInvariant()
$assets = New-Object 'System.Collections.Generic.List[object]'
$occurrences = New-Object 'System.Collections.Generic.List[object]'
$nativeBytes = @{}
$buildStart = [Diagnostics.Stopwatch]::StartNew()
$fixtureSha = [Security.Cryptography.SHA256]::Create()
try {
for ($index = 0; $index -lt $assetCount; $index++) {
    $id = 'tex:{0:d4}' -f $index
    $name = 'asset-{0:d4}.png' -f $index
    $path = Join-Path $textures $name
    $bitmap = New-Object Drawing.Bitmap(2, 3)
    try {
        for ($y = 0; $y -lt 3; $y++) {
            for ($x = 0; $x -lt 2; $x++) { $bitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb(255, ($index % 256), (($index * 7) % 256), (($index * 13) % 256))) }
        }
        $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    $nativeBytes[$id] = [BitConverter]::ToString($fixtureSha.ComputeHash([IO.File]::ReadAllBytes($path))).Replace('-','')
    $assets.Add([pscustomobject]@{
        AssetId = $id; Path = '..\textures\' + $name; Width = '2'; Height = '3'
        PixelHash = [DqixTextureCatalog]::Read($path).Hash; Category = 'UI'; SourceTexture = 'synthetic'
        SourcePath = $sourceFile; SourceSHA256 = $sourceHash; OccurrenceCount = '1'
    })
    $occurrences.Add([pscustomobject]@{
        AssetId = $id; Path = '..\textures\' + $name; CanonicalPath = '..\textures\' + $name
        SourcePath = $sourceFile; SourceSHA256 = $sourceHash; Source = 'alias-' + $id; OriginalId = 'alias-' + $id
    })
}
} finally { $fixtureSha.Dispose() }
$buildStart.Stop()
$assets | Export-Csv -LiteralPath (Join-Path $manifests 'assets.csv') -NoTypeInformation -Encoding UTF8
$occurrences | Export-Csv -LiteralPath (Join-Path $manifests 'occurrences.csv') -NoTypeInformation -Encoding UTF8
$ids = @($assets | ForEach-Object { $_.AssetId })
function Invoke-Export([string]$parent) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $result = [DqixTextureExport]::Export($assets.ToArray(), $occurrences.ToArray(), $manifests, $ids, $parent, $null, $null)
    $watch.Stop()
    return [pscustomobject]@{ Result = $result; Seconds = $watch.Elapsed.TotalSeconds }
}
$first = Invoke-Export (Join-Path $run 'export-1')
$second = Invoke-Export (Join-Path $run 'export-2')
Write-Host ('Measured: fixture build {0:N2} s, export 1 {1:N2} s, export 2 {2:N2} s.' -f $buildStart.Elapsed.TotalSeconds, $first.Seconds, $second.Seconds)
Assert 'both runs export every asset' ($first.Result.AssetCount -eq $assetCount -and $second.Result.AssetCount -eq $assetCount)
Assert 'both runs export every occurrence' ($first.Result.OccurrenceCount -eq $assetCount -and $second.Result.OccurrenceCount -eq $assetCount)
$filesFirst = @(Get-ChildItem -LiteralPath (Join-Path $first.Result.OutputDirectory 'textures') -Filter '*.png')
$filesSecond = @(Get-ChildItem -LiteralPath (Join-Path $second.Result.OutputDirectory 'textures') -Filter '*.png')
Assert 'each run writes exactly one PNG per asset' ($filesFirst.Count -eq $assetCount -and $filesSecond.Count -eq $assetCount)
$rowsFirst = @(Import-Csv (Join-Path $first.Result.OutputDirectory 'assets.csv'))
$rowsSecond = @(Import-Csv (Join-Path $second.Result.OutputDirectory 'assets.csv'))
Assert 'export names are deterministic across runs' ((@($rowsFirst | Select-Object -ExpandProperty Path) -join '|') -ceq (@($rowsSecond | Select-Object -ExpandProperty Path) -join '|'))
$mismatch = New-Object 'System.Collections.Generic.List[string]'
$firstHashes = @{}
$exportSha = [Security.Cryptography.SHA256]::Create()
try {
    foreach ($row in $rowsFirst) {
        $expected = $nativeBytes[$row.AssetId]
        $actual = [BitConverter]::ToString($exportSha.ComputeHash([IO.File]::ReadAllBytes((Join-Path $first.Result.OutputDirectory $row.CanonicalPath)))).Replace('-','')
        $firstHashes[$row.AssetId] = $actual
        if ($actual -cne $expected) { $mismatch.Add($row.AssetId) }
    }
} finally { $exportSha.Dispose() }
Assert 'every exported PNG is byte-identical to its native source' ($mismatch.Count -eq 0)
$rowsSecondById = @{}
foreach ($row in $rowsSecond) { $rowsSecondById[$row.AssetId] = $row }
$mirrorMismatch = New-Object 'System.Collections.Generic.List[string]'
$exportSha = [Security.Cryptography.SHA256]::Create()
try {
    foreach ($row in $rowsFirst) {
        $mirror = $rowsSecondById[$row.AssetId]
        $left = $firstHashes[$row.AssetId]
        $right = [BitConverter]::ToString($exportSha.ComputeHash([IO.File]::ReadAllBytes((Join-Path $second.Result.OutputDirectory $mirror.CanonicalPath)))).Replace('-','')
        if ($left -cne $right) { $mirrorMismatch.Add($row.AssetId) }
    }
} finally { $exportSha.Dispose() }
Assert 'the second run reproduces the first byte for byte' ($mirrorMismatch.Count -eq 0)
$proofFirst = Get-Content (Join-Path $first.Result.OutputDirectory 'verification.json') -Raw | ConvertFrom-Json
$proofSecond = Get-Content (Join-Path $second.Result.OutputDirectory 'verification.json') -Raw | ConvertFrom-Json
Assert 'verification covers every asset in both runs' ($proofFirst.Completed -and $proofSecond.Completed -and @($proofFirst.Verification).Count -eq $assetCount -and @($proofSecond.Verification).Count -eq $assetCount)
Assert 'native source binaries are never copied' (@(Get-ChildItem $first.Result.OutputDirectory -Recurse -File | Where-Object Extension -eq '.bin').Count -eq 0)
Assert 'the first run stays under the pathological ceiling' ($first.Seconds -lt $ceilingSeconds)
Assert 'the second run stays under the pathological ceiling' ($second.Seconds -lt $ceilingSeconds)
$perAssetMilliseconds = ($first.Seconds * 1000.0) / $assetCount
$ratio = if ($first.Seconds -gt 0) { $second.Seconds / $first.Seconds } else { 1.0 }
$receipt = [pscustomobject]@{
    SchemaVersion = 1
    Kind = 'dqix-synthetic-export-throughput'
    AssetCount = $assetCount
    FixtureBuildSeconds = [Math]::Round($buildStart.Elapsed.TotalSeconds, 3)
    FirstExportSeconds = [Math]::Round($first.Seconds, 3)
    SecondExportSeconds = [Math]::Round($second.Seconds, 3)
    PerAssetMilliseconds = [Math]::Round($perAssetMilliseconds, 3)
    SecondToFirstRatio = [Math]::Round($ratio, 3)
    CeilingSeconds = $ceilingSeconds
    DeterministicNames = $true
    ByteExact = ($mismatch.Count -eq 0 -and $mirrorMismatch.Count -eq 0)
    Note = 'Synthetic 2x3 PNG catalog; measures the export path only, not a ROM build.'
}
[IO.File]::WriteAllText((Join-Path $run 'receipt.json'), ($receipt | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding($false)))
Assert 'the run records its measurement' (Test-Path -LiteralPath (Join-Path $run 'receipt.json'))
Write-Host ('{0} throughput assertions passed; {1:N1} ms per asset. Receipt: {2}' -f $checks.Count, $perAssetMilliseconds, (Join-Path $run 'receipt.json'))
if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}
