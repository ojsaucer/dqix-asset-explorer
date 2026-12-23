# Read-only resource census for one NDS ROM. Writes census.csv and census-summary.json to -Out.
# It never writes to the ROM, to a prepared workspace, or to the application's own folders.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Out = (Join-Path $env:TEMP 'dqix-census'),
    [switch]$Members
)

$ErrorActionPreference = 'Stop'
$romPath = (Resolve-Path $Rom).Path
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $root 'src\DqixDesktop\Data\DqixCensusRules.cs'),
    (Join-Path $PSScriptRoot 'DqixRomCensus.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$json = [DqixRomCensus]::Run($romPath, $outPath, [bool]$Members)
$summary = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json

Write-Host ("summary: " + $json)
Write-Host ("rom: " + $summary.Rom.GameCode + " " + $summary.Rom.SHA256 + " " + $summary.Rom.Bytes + " bytes")
Write-Host ("fat entries: " + $summary.RomFileSystem.FatEntries + " named " + $summary.Population.NamedByFnt + " overlays " + $summary.Population.NamedByOverlayTable + " unnamed " + $summary.Population.Unnamed)
Write-Host ("unique contents: " + $summary.Population.UniqueContents + " duplicates hidden: " + $summary.Population.DuplicateOccurrencesHidden)
Write-Host ("bytes: " + $summary.Population.Bytes + " unique bytes: " + $summary.Population.UniqueBytes + " empty: " + $summary.Population.EmptyOccurrences)
Write-Host ("elapsed: " + $summary.ElapsedSeconds + " s, " + $summary.OccurrencesPerSecond + " entries/s, " + $summary.BytesPerSecond + " bytes/s")
Write-Host ("capability: all " + $summary.Capability.Occurrences + " raw " + $summary.Capability.RawExportAll + " reader " + $summary.Capability.NativeReader + " preview " + $summary.Capability.Preview + " export " + $summary.Capability.ConvertedExport + " no-reader " + $summary.Capability.NoNativeReader + " refused-structure " + $summary.Capability.RefusedStructure)
Write-Host ("capability without code and .svn-base: " + $summary.Capability.AdjustedOccurrences + " raw " + $summary.Capability.RawExportAdjusted + " reader " + $summary.Capability.NativeReaderAdjusted + " preview " + $summary.Capability.PreviewAdjusted + " export " + $summary.Capability.ConvertedExportAdjusted + " no-reader " + $summary.Capability.NoNativeReaderAdjusted + " refused-structure " + $summary.Capability.RefusedStructureAdjusted + " excluded " + $summary.Capability.ExcludedOccurrences)
Write-Host 'families (occurrences, unique, bytes, reader, preview, export):'
foreach ($family in $summary.Families) {
    Write-Host ("  " + $family.Family + ": " + $family.Occurrences + " / " + $family.UniqueContents + " / " + $family.Bytes + " / " + $family.NativeReader + " / " + $family.Preview + " / " + $family.ConvertedExport)
}
$part = $summary.Partition
Write-Host ("partition: rom " + $part.RomBytes + " fat-entry " + $part.FatEntryBytes + " non-fat " + $part.NonFatBytes + " gap " + $part.GapBytes + " overlap " + $part.OverlapBytes + " matches " + $part.Matches)
Write-Host ("recursion: containers " + $summary.Recursion.ContainersVisited + " max member depth " + $summary.Recursion.MaxMemberDepth + " cycle stops " + $summary.Recursion.CycleStops)
foreach ($state in $summary.CapabilityStates) { Write-Host ("state " + $state.State + ": " + $state.Occurrences + " / " + $state.UniqueContents + " (" + $state.Basis + ")") }
if ($summary.Members) {
    Write-Host ("members: archives " + $summary.Members.ArchivesOpened + " refused " + $summary.Members.ArchivesRefused + " members " + $summary.Members.Members + " unique " + $summary.Members.UniqueContents + " bytes " + $summary.Members.Bytes)
}
