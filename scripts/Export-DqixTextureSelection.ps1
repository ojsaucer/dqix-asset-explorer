<#
.SYNOPSIS
Exports selected unique textures as verified, byte-exact PNG copies.
.DESCRIPTION
Imports trusted assets.csv and occurrences.csv from ManifestDirectory. Creates
a fresh export child of an existing OutputParent, never copies native binaries,
and preserves every selected asset's occurrence fields. CanonicalPath and Path
(when present) consistently resolve relative to the export. Occurrences are indexed
once; shared native sources are hashed once during validation and rehashed before
completion. Failures after safe destination allocation retain an incomplete
export-report.json. The direct C# API supports preprocessing/verification cancellation.
.EXAMPLE
.\Export-DqixTextureSelection.ps1 -ManifestDirectory .\TEXTURE_LIBRARY_V2.work\refined-cohort-20261012\manifests -SelectedAssetIds texture_id -OutputParent .\exports
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ManifestDirectory,
    [Parameter(Mandatory)][string[]]$SelectedAssetIds,
    [Parameter(Mandatory)][string]$OutputParent
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureExport' -as [type])) {
    $references = @('System.Drawing', [System.Management.Automation.PSObject].Assembly.Location)
    if ('DqixTextureCatalog' -as [type]) {
        $references += [DqixTextureCatalog].Assembly.Location
        if (-not $references[-1]) { throw 'Catalog was compiled in memory. Load catalog and export together in a fresh PowerShell process.' }
        Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\DqixTextureExport.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs" -ReferencedAssemblies $references
    } else {
        Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\DqixTextureCatalog.cs", "$PSScriptRoot\..\src\DqixDesktop\DqixTextureExport.cs" -ReferencedAssemblies $references
    }
}
$manifest = [IO.Path]::GetFullPath($ManifestDirectory)
$assetsHash = (Get-FileHash -LiteralPath (Join-Path $manifest 'assets.csv') -Algorithm SHA256).Hash
$occurrencesHash = (Get-FileHash -LiteralPath (Join-Path $manifest 'occurrences.csv') -Algorithm SHA256).Hash
$assets = @(Import-Csv -LiteralPath (Join-Path $manifest 'assets.csv'))
$occurrences = @(Import-Csv -LiteralPath (Join-Path $manifest 'occurrences.csv'))
if ($assetsHash -cne (Get-FileHash -LiteralPath (Join-Path $manifest 'assets.csv') -Algorithm SHA256).Hash -or
    $occurrencesHash -cne (Get-FileHash -LiteralPath (Join-Path $manifest 'occurrences.csv') -Algorithm SHA256).Hash) {
    throw 'Trusted manifests changed while importing the selection.'
}
[DqixTextureExport]::Export($assets, $occurrences, $manifest, $SelectedAssetIds,
    [IO.Path]::GetFullPath($OutputParent), $null, $null)
