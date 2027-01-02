[CmdletBinding()]
param(
    [string]$Workspace = 'J:\dqix-synthetic-workspace\proof-2027-01-02\workspace'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$servicePath = Join-Path $repo 'src\DqixDesktop\Data\DqixSemanticIndexService.cs'
$service = [IO.File]::ReadAllText($servicePath)
$prebuilt = $service.IndexOf('if (!force && existing.IsLoaded)', [StringComparison]::Ordinal)
$ensure = $service.IndexOf('summary = Ensure(workspace, force)', [StringComparison]::Ordinal)
if ($prebuilt -lt 0 -or $ensure -le $prebuilt) { throw 'Prebuilt semantic index must be checked before prepared-table generation.' }
Write-Host 'PASS: valid prebuilt index is preferred before table generation'

$indexPath = Join-Path $Workspace 'SEMANTIC_INDEX\semantic-index.json'
$tablePath = Join-Path $Workspace 'UNPACKED\data\data\prm\mon_data.gp2'
if (!(Test-Path -LiteralPath $indexPath -PathType Leaf)) { throw 'Prebuilt-index case requires the supplied synthetic workspace index.' }
if (Test-Path -LiteralPath $tablePath -PathType Leaf) { throw 'Prebuilt-index fixture unexpectedly contains prepared monster tables.' }
$document = Get-Content -LiteralPath $indexPath -Raw | ConvertFrom-Json
$manifest = Get-Content -LiteralPath (Join-Path $Workspace 'SEMANTIC_INDEX\semantic-index.manifest.json') -Raw | ConvertFrom-Json
$actualHash = (Get-FileHash -LiteralPath $indexPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($document.Entities.Count -ne 10 -or $manifest.Output.SHA256.ToLowerInvariant() -ne $actualHash) {
    throw 'Prebuilt-index fixture is not the expected verified 10-entity index.'
}
$verifiedResources = @($document.Entities | ForEach-Object { $_.Resources } | Where-Object { $_.Confidence -eq 'verified' }).Count
if ($verifiedResources -ne 26) { throw "Expected 26 verified resources, got $verifiedResources." }
Write-Host 'PASS: prebuilt-only workspace has no prepared-table input'
Write-Host 'PASS: prebuilt index validates to 10 entities and 26 verified resources'

if (!$service.Contains('No prebuilt SEMANTIC_INDEX\\semantic-index.json is present') -or
    !$service.Contains('prepared-table index could not be built')) {
    throw 'The neither-present path must name both the missing prebuilt index and failed table-backed build.'
}
Write-Host 'PASS: neither-present path reports both missing inputs'

if (!$service.Contains('summary = Ensure(workspace, force)') -or
    !$service.Contains('return DqixSemanticIndex.Load(workspace, "")')) {
    throw 'Prepared-tables-only path must keep the existing generator then load flow.'
}
Write-Host 'PASS: prepared-tables-only path still generates then loads'
Write-Host 'PASS: 5 semantic-index startup checks'
