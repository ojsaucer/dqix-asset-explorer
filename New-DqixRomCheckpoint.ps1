<#
.SYNOPSIS
ROM-only checkpoint producer: validates prepared manifests and writes viewer-checkpoint.json.
.DESCRIPTION
Validates canonical assets/occurrences counts and image pixels, then writes a
checkpoint with Status='validated' and ArtifactValidated=$true. No baseline
preservation is claimed (first run). SourceRoot defaults to the manifest parent.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ManifestDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$SourceRoot,
    [string]$RomSHA256,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixFileSafety.ps1"
. "$PSScriptRoot\DqixCatalogIntegrity.ps1"
$manifests = Get-DqixLocalPath ((Resolve-Path -LiteralPath $ManifestDirectory).Path)
if (!$SourceRoot) { $SourceRoot = Split-Path $manifests -Parent }
$source = Get-DqixLocalPath ((Resolve-Path -LiteralPath $SourceRoot).Path)
if (!(Test-DqixInside $manifests $source)) { throw 'Manifest directory escapes source root.' }
if ($RomSHA256 -and $RomSHA256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid ROM SHA256.' }
$output = Assert-DqixFreshOutput $OutputDirectory @($manifests)
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureCatalog' -as [type])) {
    Add-Type -Path "$PSScriptRoot\DqixTextureCatalog.cs" -ReferencedAssemblies @('System.Drawing',[Management.Automation.PSObject].Assembly.Location)
}
$inputs = @{}
foreach ($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json','obg-sources.csv')) {
    $p = Join-Path $manifests $name
    if (Test-Path -LiteralPath $p) { $inputs[$name] = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash }
}
$manifestList = @()
foreach ($required in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json')) {
    if (!$inputs.ContainsKey($required)) { throw "Required catalog manifest missing: $required" }
}
$integrity = Assert-DqixCatalogIntegrity $manifests $source $CancellationToken
foreach ($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json','obg-sources.csv')) {
    $p = Join-Path $manifests $name
    if (Test-Path -LiteralPath $p) {
        if ((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -cne $inputs[$name]) { throw 'Manifest changed during validation.' }
        $manifestList += [ordered]@{ Name = $name; SHA256 = $inputs[$name] }
    }
}
$checkpoint = [ordered]@{
    SchemaVersion = 1
    Status = 'validated'
    ArtifactValidated = $true
    CoverageAudited = $false
    FullyExported = $false
    PublicationPerformed = $false
    ManifestDirectory = $manifests
    DataWorkspace = $source
    RomSHA256 = $RomSHA256
    CanonicalAssets = $integrity.Assets
    Occurrences = $integrity.Occurrences
    PreservedBaselineAssets = 0
    PreservedBaselineOccurrences = 0
    Inputs = $inputs
    Manifests = $manifestList
}
$CancellationToken.ThrowIfCancellationRequested()
[void][IO.Directory]::CreateDirectory($output)
Set-Content -LiteralPath (Join-Path $output 'INCOMPLETE.txt') -Value 'Checkpoint write in progress.' -Encoding UTF8
$checkpoint | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'viewer-checkpoint.json') -Encoding UTF8
Remove-Item -LiteralPath (Join-Path $output 'INCOMPLETE.txt')
Write-Host "Wrote checkpoint: $output\viewer-checkpoint.json (assets=$($integrity.Assets), occurrences=$($integrity.Occurrences))"
[pscustomobject]$checkpoint
