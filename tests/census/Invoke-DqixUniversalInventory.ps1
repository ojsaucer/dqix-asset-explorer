# Read-only universal resource inventory for one NDS ROM.
# Writes universal-inventory.json and universal-inventory-summary.json to -Out.
# It never writes to the ROM, to a prepared workspace, or to the application's own folders.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Workspace = '',
    [string]$Out = (Join-Path $env:TEMP 'dqix-universal-inventory')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$romPath = (Resolve-Path -LiteralPath $Rom).Path
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path

$workspacePath = ''
if (-not [string]::IsNullOrWhiteSpace($Workspace)) {
    $workspacePath = (Resolve-Path -LiteralPath $Workspace).Path
    if ($outPath.StartsWith($workspacePath.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        $outPath.Equals($workspacePath.TrimEnd('\', '/'), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Output directory must be outside the prepared workspace.'
    }
    if ($romPath.StartsWith($workspacePath.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'ROM must not be inside the prepared workspace.'
    }
}
if ($romPath.StartsWith($outPath.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output directory must not contain the ROM.'
}

Add-Type -AssemblyName System.Drawing
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGp2Extractor.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixAssetContainers.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixNarc.cs'),
    (Join-Path $root 'src\DqixDesktop\Graphics\DqixGraphics.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixRomImport.cs'),
    (Join-Path $root 'src\DqixDesktop\Data\DqixCensusRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Data\DqixUniversalInventory.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions', 'System.Drawing') -ErrorAction Stop

$started = Get-Date
$inventoryPath = [DqixUniversalInventory]::Run($romPath, $workspacePath, $outPath)
$elapsed = ((Get-Date) - $started).TotalSeconds
$inventory = Get-Content -LiteralPath $inventoryPath -Raw -Encoding UTF8 | ConvertFrom-Json
$summaryPath = Join-Path $outPath 'universal-inventory-summary.json'
$summary = Get-Content -LiteralPath $summaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
$s = $summary.Summary

Write-Host ("inventory: " + $inventoryPath)
Write-Host ("summary: " + $summaryPath)
Write-Host ("inventory sha256: " + (Get-FileHash -LiteralPath $inventoryPath -Algorithm SHA256).Hash.ToLowerInvariant())
Write-Host ("summary sha256: " + (Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash.ToLowerInvariant())
Write-Host ("rom: " + $summary.Rom.GameCode + " " + $summary.Rom.SHA256 + " " + $summary.Rom.Bytes + " bytes")
Write-Host ("entries: " + $s.TotalEntries + " (rom files " + $s.Layers.RomFiles + ", members " + $s.Layers.ArchiveMembers + ", regions " + $s.Layers.NonFatRegions + ", gaps " + $s.Layers.Gaps + ")")
Write-Host ("unique contents: " + $s.UniqueContents + " duplicate occurrences: " + $s.DuplicateOccurrences + " duplicate groups: " + $s.DuplicateGroups)
Write-Host ("identification: identified " + $s.IdentifiedEntries + ", probable " + $s.ProbableEntries + ", unknown " + $s.UnknownEntries + "; refused parse " + $s.RefusedEntries)
Write-Host ("containers: discovered " + $s.Containers.Discovered + ", opened " + $s.Containers.Opened + ", refused " + $s.Containers.Refused + ", max depth " + $s.Containers.MaxDepth)
$kinds = @()
foreach ($p in $s.Containers.Kinds.PSObject.Properties) { $kinds += ($p.Name + '=' + $p.Value) }
Write-Host ("container kinds: " + ($kinds -join ', '))
$ext = $s.Extraction
Write-Host ("extraction: workspace " + $ext.Workspace + ", on-demand " + $ext.OnDemand + ", mismatch " + $ext.Mismatch + ", unavailable " + $ext.Unavailable)
$w = $s.WorkspaceCheck
if ($w.Checked) {
    Write-Host ("workspace check: files " + $w.FilesInWorkspaceUnpacked + ", mapped " + $w.MappedFiles + ", matched " + $w.Matched + ", mismatch " + $w.MismatchedCount + ", missing " + $w.MissingCount + ", unmapped " + $w.UnmappedCount)
}
$part = $s.BytePartition
Write-Host ("byte partition: rom " + $part.RomBytes + ", fat " + $part.FatEntryBytes + ", regions " + $part.RegionBytes + ", gaps " + $part.GapBytes + ", overlap " + $part.OverlapBytes + ", matches " + $part.Matches)
Write-Host ("elapsed: " + [Math]::Round($elapsed, 2) + " s")
