<#
.SYNOPSIS
ROM-only checkpoint producer: validates prepared manifests and writes viewer-checkpoint.json.
.DESCRIPTION
Validates canonical assets/occurrences counts and image pixels, then writes a
checkpoint with Status='validated' and ArtifactValidated=$true. No baseline
preservation is claimed (first run). SourceRoot defaults to the manifest parent.
Map-bearing catalogs require explicit SourceRoot. Map checks establish internal
row/file consistency, not independently verified source-label provenance.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ManifestDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$SourceRoot,
    [string]$RomSHA256,
    [switch]$IncludeResourcePackages,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Same rule as PreparationPaths: record the build-relative manifest folder and data workspace,
# the same relative fields CheckpointStage writes. No absolute host path reaches the checkpoint.
function Get-DqixPreparationRelativePath([string]$Root, [string]$Path) {
    if ([string]::IsNullOrEmpty($Path)) { return $Path }
    if (-not [IO.Path]::IsPathRooted($Path)) { return $Path }
    $full = [IO.Path]::GetFullPath($Path)
    $tree = [IO.Path]::GetFullPath($Root).TrimEnd([char[]]@('\','/'))
    if ([string]::Equals($full, $tree, [StringComparison]::OrdinalIgnoreCase)) { return '.' }
    if ($full.StartsWith($tree + '\', [StringComparison]::OrdinalIgnoreCase)) { return $full.Substring($tree.Length + 1) }
    return $Path
}
. "$PSScriptRoot\DqixFileSafety.ps1"
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixCatalogIntegrity.ps1"
$manifests = Get-DqixLocalPath ((Resolve-Path -LiteralPath $ManifestDirectory).Path)
$explicitSourceRoot = ![string]::IsNullOrWhiteSpace($SourceRoot)
if (!$SourceRoot) { $SourceRoot = Split-Path $manifests -Parent }
$source = Get-DqixLocalPath ((Resolve-Path -LiteralPath $SourceRoot).Path)
if (!(Test-DqixInside $manifests $source)) { throw 'Manifest directory escapes source root.' }
if ($RomSHA256 -and $RomSHA256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid ROM SHA256.' }
$output = Assert-DqixFreshOutput $OutputDirectory @($manifests)
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureCatalog' -as [type])) {
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'))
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
$mapIndex = Join-Path $manifests 'obg-sources.csv'
if (Test-Path -LiteralPath $mapIndex) {
    if (!$explicitSourceRoot) { throw 'Map rows require an explicit prepared data SourceRoot.' }
    if (!('DqixObg' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing }
    $maps = @(Import-Csv -LiteralPath $mapIndex)
    if ($maps.Count -ne 268) { throw 'OBG index must contain 268-source inventory rows.' }
    $mapKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $mapIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $originalIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $mapPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($map in $maps) {
        $CancellationToken.ThrowIfCancellationRequested()
        if ([string]::IsNullOrWhiteSpace($map.Source) -or !$mapKeys.Add($map.Source)) { throw 'OBG index has missing or duplicate Source identities.' }
        foreach ($identity in @('Id','OriginalId')) {
            if ($map.PSObject.Properties[$identity]) {
                $added = if ($identity -eq 'Id') { $mapIds.Add($map.$identity) } else { $originalIds.Add($map.$identity) }
                if ([string]::IsNullOrWhiteSpace($map.$identity) -or !$added) { throw "OBG index has missing or duplicate $identity identities." }
            }
        }
        $mapPath = $map.SourcePath
        if (!$mapPath) { throw 'OBG index row has no SourcePath.' }
        if ([IO.Path]::IsPathRooted($mapPath)) {
            # Accept only fully qualified local drive paths. Drive-relative
            # (C:foo) and root-relative (\foo) spellings depend on the process
            # current directory and are not the legacy absolute contract.
            if ($mapPath -notmatch '^[A-Za-z]:[\\/]') { throw 'Legacy OBG SourcePath must be a fully qualified local drive path.' }
            $pathRoot = [IO.Path]::GetPathRoot($mapPath)
            if (!(Test-DqixSafeRelativePath $mapPath.Substring($pathRoot.Length))) { throw 'Legacy OBG SourcePath contains unsafe path segments.' }
            $path = Get-DqixLocalPath $mapPath
            if (!(Test-DqixInside $path $source)) { throw 'Legacy absolute OBG source escapes the prepared data workspace.' }
            $null = Get-DqixSafeRelativePath $path $source 'Legacy OBG SourcePath'
        } else {
            $path = Resolve-DqixSafeRelativePath $source $mapPath 'OBG SourcePath'
        }
        if (!$mapPaths.Add($path)) { throw 'OBG index contains duplicate resolved source paths.' }
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or $map.SourceSHA256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'OBG index source identity is invalid or changed.' }
        $bytes = [IO.File]::ReadAllBytes($path)
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') }
        finally { $sha.Dispose() }
        if ($hash -ine $map.SourceSHA256) { throw 'OBG index source identity is invalid or changed.' }
        $native = [DqixObg]::Read($bytes)
        foreach ($field in @('Width','Height','TileCount')) {
            if ([string]$map.$field -notmatch '^[0-9]+$') { throw 'OBG index native layout fields must be integers.' }
        }
        if ($native.WidthTiles*8 -ne [int]$map.Width -or $native.HeightTiles*8 -ne [int]$map.Height -or
            $native.TileCount -ne [int]$map.TileCount) { throw 'OBG index native layout changed.' }
        foreach ($field in @('PaletteOffset','PixelOffset','ScreenOffset')) {
            if ($map.PSObject.Properties[$field] -and ([string]$map.$field -notmatch '^[0-9]+$' -or [int]$map.$field -ne $native.$field)) { throw 'OBG index native layout offsets changed.' }
        }
    }
}
foreach ($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json','obg-sources.csv')) {
    $p = Join-Path $manifests $name
    if ($inputs.ContainsKey($name)) {
        # The captured set is frozen. A manifest that disappears after capture
        # must fail closed instead of being silently omitted from the checkpoint.
        if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw "Manifest disappeared during validation: $name" }
        if ((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -cne $inputs[$name]) { throw 'Manifest changed during validation.' }
        $manifestList += [ordered]@{ Name = $name; SHA256 = $inputs[$name] }
    } elseif (Test-Path -LiteralPath $p) {
        throw "Manifest appeared during validation: $name"
    }
}
if ($manifestList.Count -ne $inputs.Count) { throw 'Manifest set changed during validation.' }
$checkpoint = [ordered]@{
    SchemaVersion = 1
    Status = 'validated'
    ArtifactValidated = $true
    CoverageAudited = $false
    FullyExported = $false
    PublicationPerformed = $false
    ManifestDirectory = Get-DqixPreparationRelativePath $source $manifests
    DataWorkspace = Get-DqixPreparationRelativePath $source $source
    RomSHA256 = $RomSHA256
    CanonicalAssets = $integrity.Assets
    Occurrences = $integrity.Occurrences
    PreservedBaselineAssets = 0
    PreservedBaselineOccurrences = 0
    Inputs = $inputs
    Manifests = $manifestList
}
if($IncludeResourcePackages){
    . "$PSScriptRoot\DqixResourcePackages.ps1"
    $checkpoint.ResourcePackages=New-DqixResourcePackageBinding $source $RomSHA256 $CancellationToken
}
$CancellationToken.ThrowIfCancellationRequested()
[void][IO.Directory]::CreateDirectory($output)
Set-Content -LiteralPath (Join-Path $output 'INCOMPLETE.txt') -Value 'Checkpoint write in progress.' -Encoding UTF8
$checkpoint | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'viewer-checkpoint.json') -Encoding UTF8
Remove-Item -LiteralPath (Join-Path $output 'INCOMPLETE.txt')
Write-Host "Wrote checkpoint: $output\viewer-checkpoint.json (assets=$($integrity.Assets), occurrences=$($integrity.Occurrences))"
[pscustomobject]$checkpoint
