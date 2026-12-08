[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
function Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function CountCsv([string]$Path) { if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { return 0 }; return @((Import-Csv -LiteralPath $Path)).Count }
$checkpointFile = (Resolve-Path -LiteralPath $CheckpointPath).Path
$checkpoint = Get-Content -LiteralPath $checkpointFile -Raw | ConvertFrom-Json
if ($checkpoint.Status -ne 'validated' -or !$checkpoint.ArtifactValidated) { throw 'Checkpoint is not validated.' }
$manifest = (Resolve-Path -LiteralPath $checkpoint.ManifestDirectory).Path
$assetsPath = Join-Path $manifest 'assets.csv'
$occurrencesPath = Join-Path $manifest 'occurrences.csv'
$summaryPath = Join-Path $manifest 'summary.json'
foreach ($path in @($assetsPath,$occurrencesPath,$summaryPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Checkpoint input missing: $path" } }
$summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
$assetRows = @(Import-Csv -LiteralPath $assetsPath)
$occurrenceRows = @(Import-Csv -LiteralPath $occurrencesPath)
$assetCount = $assetRows.Count
$occurrenceCount = $occurrenceRows.Count
$sumOccurrenceCount = 0
foreach ($row in $assetRows) { $n = 0; if ([int]::TryParse([string]$row.OccurrenceCount, [ref]$n)) { $sumOccurrenceCount += $n } }
if ($assetCount -ne [int]$checkpoint.CanonicalAssets) { throw "Asset count mismatch: CSV=$assetCount checkpoint=$($checkpoint.CanonicalAssets)" }
if ($occurrenceCount -ne [int]$checkpoint.Occurrences) { throw "Occurrence count mismatch: CSV=$occurrenceCount checkpoint=$($checkpoint.Occurrences)" }
if ($sumOccurrenceCount -ne $occurrenceCount) { throw "Occurrence reconciliation mismatch: asset sums=$sumOccurrenceCount rows=$occurrenceCount" }
$categories = @($assetRows | Group-Object Category | ForEach-Object {
    [ordered]@{ name = [string]$_.Name; assets = $_.Count; occurrences = (@($_.Group | ForEach-Object { $n=0; [int]::TryParse([string]$_.OccurrenceCount,[ref]$n) | Out-Null; $n } | Measure-Object -Sum).Sum) }
})
$report = [ordered]@{
    schemaVersion = 1
    reportId = 'g2-real-prepared-checkpoint-texture-library'
    status = 'measured-scope-not-full-catalog'
    checkpoint = [ordered]@{
        path = $checkpointFile; sha256 = Hash $checkpointFile; status = $checkpoint.Status
        romSha256 = $checkpoint.RomSHA256; dataWorkspace = $checkpoint.DataWorkspace
        manifestDirectory = $manifest
    }
    inputHashes = [ordered]@{ assetsCsv = Hash $assetsPath; occurrencesCsv = Hash $occurrencesPath; summaryJson = Hash $summaryPath }
    totals = [ordered]@{
        assets = $assetCount; occurrences = $occurrenceCount
        viewable = [int]$summary.VerifiedCopies; metadataOnly = 0; unsupported = 0; corrupted = [int]$summary.InvalidImages; assemblyRequired = 0
    }
    reconciliation = [ordered]@{ checkpointAssets = [int]$checkpoint.CanonicalAssets; checkpointOccurrences = [int]$checkpoint.Occurrences; assetOccurrenceSum = $sumOccurrenceCount; passed = $true }
    familyCounts = @([ordered]@{ family = 'texture'; assets = $assetCount; occurrences = $occurrenceCount; viewable = [int]$summary.VerifiedCopies; metadataOnly = 0; unsupported = 0; corrupted = [int]$summary.InvalidImages; assemblyRequired = 0 })
    categoryCounts = $categories
    notCoveredByThisCheckpointCatalog = @('model','sprite','map','font','audio','player-part')
    provenance = 'prepared checkpoint TEXTURE_LIBRARY assets.csv/occurrences.csv/summary.json; no inferred non-texture counts'
    generatedAt = [DateTime]::UtcNow.ToString('o')
}
$dir = Split-Path -Parent $OutputPath
if ($dir -and !(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Output "Wrote G2 real prepared-checkpoint receipt: $OutputPath"
