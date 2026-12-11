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

Add-Type -Path (Join-Path $PSScriptRoot 'DqixRomCensus.cs') `
    -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$json = [DqixRomCensus]::Run($romPath, $outPath, [bool]$Members)
$summary = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json

Write-Host ("summary: " + $json)
Write-Host ("rom: " + $summary.Rom.GameCode + " " + $summary.Rom.SHA256 + " " + $summary.Rom.Bytes + " bytes")
Write-Host ("fat entries: " + $summary.Population.Occurrences + " named " + $summary.Population.NamedByFnt + " overlays " + $summary.Population.NamedByOverlayTable + " unnamed " + $summary.Population.Unnamed)
Write-Host ("unique contents: " + $summary.Population.UniqueContents + " duplicates hidden: " + $summary.Population.DuplicateOccurrencesHidden)
Write-Host ("bytes: " + $summary.Population.Bytes + " unique bytes: " + $summary.Population.UniqueBytes + " empty: " + $summary.Population.EmptyOccurrences)
Write-Host ("elapsed: " + $summary.ElapsedSeconds + " s, " + $summary.OccurrencesPerSecond + " entries/s, " + $summary.BytesPerSecond + " bytes/s")
Write-Host 'families (occurrences, unique, bytes, reader, preview, export):'
foreach ($family in $summary.Families) {
    Write-Host ("  " + $family.Family + ": " + $family.Occurrences + " / " + $family.UniqueContents + " / " + $family.Bytes + " / " + $family.NativeReader + " / " + $family.Preview + " / " + $family.ConvertedExport)
}
if ($summary.Members) {
    Write-Host ("members: archives " + $summary.Members.ArchivesOpened + " refused " + $summary.Members.ArchivesRefused + " members " + $summary.Members.Members + " unique " + $summary.Members.UniqueContents + " bytes " + $summary.Members.Bytes)
}
