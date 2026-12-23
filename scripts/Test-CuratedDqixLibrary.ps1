<#
.SYNOPSIS
Checks curated image integrity and source mappings, not whole-game coverage.
#>
[CmdletBinding()]
param(
    [string]$LibraryDirectory,
    [string]$SourceRoot
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$LibraryDirectory){$LibraryDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY')}
if(!$SourceRoot){$SourceRoot = (Split-Path -Parent $PSScriptRoot)}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureCatalog' -as [type])) {
    . "$PSScriptRoot\DqixHostCompile.ps1"; Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'))
}
$root = (Resolve-Path -LiteralPath $LibraryDirectory).Path.TrimEnd('\')
$assets = @(Import-Csv -LiteralPath "$root\assets.csv")
$occurrences = @(Import-Csv -LiteralPath "$root\occurrences.csv")
$failures = [Collections.Generic.List[object]]::new()
$byId = @{}
$hashes = @{}
$countByAsset = @{}
$checkedCandidates = @{}
$sourceHashes = @{}
$resolvedSourceRoot=[IO.Path]::GetFullPath($SourceRoot).TrimEnd('\')
function PortableSource([string]$RelativePath) {
    if ([IO.Path]::IsPathRooted($RelativePath)) { throw 'Portable source path must be relative.' }
    $path=[IO.Path]::GetFullPath((Join-Path $resolvedSourceRoot $RelativePath))
    if (!$path.StartsWith($resolvedSourceRoot+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Portable source path escapes source root.' }
    return $path
}
function Failure([string]$Id, [string]$Reason) {
    $failures.Add([pscustomobject]@{ Id = $Id; Reason = $Reason })
}
foreach ($asset in $assets) {
    try {
        if ($byId.ContainsKey($asset.AssetId)) { throw 'Duplicate canonical AssetId.' }
        $path = [IO.Path]::GetFullPath((Join-Path $root $asset.Path.Replace('/','\')))
        if (!$path.StartsWith($root + '\textures\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe canonical path.' }
        $pixels = [DqixTextureCatalog]::Read($path)
        if ($pixels.Hash -cne $asset.PixelHash -or $pixels.Width -ne [int]$asset.Width -or $pixels.Height -ne [int]$asset.Height) {
            throw 'Canonical pixel hash or dimensions differ from manifest.'
        }
        if ($hashes.ContainsKey($pixels.Hash)) {
            $other = [DqixTextureCatalog]::Read($hashes[$pixels.Hash])
            if ([DqixTextureCatalog]::Equal($pixels,$other)) { throw 'Exact decoded duplicate in canonical texture library.' }
        }
        $hashes[$pixels.Hash] = $path
        # Accepted set, same as the checkpoint and catalog checks: English, Neutral, and the localised
        # tags the library really writes (de, es, fr, it, Unknown).
        if ($asset.Language -notin @('English','Neutral','de','es','fr','it','Unknown')) { throw 'Language outside the accepted set admitted to primary library.' }
        if ($asset.Kind -notin @('nitro-texture','sprite-part','native-tile-sheet','obg-tile')) { throw 'Composed/unsupported image kind admitted.' }
        if ($asset.Kind -eq 'obg-tile' -and ($pixels.Width -ne 8 -or $pixels.Height -ne 8)) {
            throw 'OBG canonical targets must be native 8x8 tiles, not assembled maps.'
        }
        if (!$asset.Evidence -or !$asset.Layout -or !$asset.OriginalId -or !$asset.Source) { throw 'Missing source-layout evidence.' }
        $thumbnail = [IO.Path]::GetFullPath((Join-Path $root $asset.ThumbnailPath.Replace('/','\')))
        if (!$thumbnail.StartsWith($root + '\thumbnails\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe thumbnail path.' }
        $null = [DqixTextureCatalog]::Read($thumbnail)
        $byId[$asset.AssetId] = $asset
        $countByAsset[$asset.AssetId] = 0
    }
    catch { Failure $asset.AssetId $_.Exception.Message }
}
foreach ($occurrence in $occurrences) {
    try {
        if (!$byId.ContainsKey($occurrence.AssetId)) { throw 'Occurrence has no valid canonical asset.' }
        $asset = $byId[$occurrence.AssetId]
        $countByAsset[$occurrence.AssetId]++
        if ($occurrence.CanonicalPath -cne $asset.Path) { throw 'Occurrence points to a different canonical path.' }
        if (!$occurrence.Source -or !$occurrence.SourcePath -or !$occurrence.OriginalId -or !$occurrence.Evidence) { throw 'Occurrence provenance incomplete.' }
        $sourcePath=$occurrence.SourcePath
        $imagePath=$occurrence.ImagePath
        if ($occurrence.PSObject.Properties['SourceRelativePath'] -and $occurrence.SourceRelativePath) {
            $sourcePath=PortableSource $occurrence.SourceRelativePath
            $portableMetadata=$occurrence.ReplacementMetadata|ConvertFrom-Json
            if ($portableMetadata.PSObject.Properties['ApprovedImageRelativePath']) {
                $imagePath=PortableSource $portableMetadata.ApprovedImageRelativePath
            }
        }
        if (!(Test-Path -LiteralPath $sourcePath -PathType Leaf)) { throw 'Original source no longer exists.' }
        if ($occurrence.PSObject.Properties['SourceSHA256'] -and $occurrence.SourceSHA256) {
            if (!$sourceHashes.ContainsKey($sourcePath)) {
                $sourceHashes[$sourcePath]=(Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
            }
            if ($sourceHashes[$sourcePath] -ine $occurrence.SourceSHA256) { throw 'Original source bytes changed since mapping.' }
            if (!$occurrence.StableSourceKey -or !$occurrence.SourceRelativePath) { throw 'Portable source identity incomplete.' }
            $metadata=$occurrence.ReplacementMetadata|ConvertFrom-Json
            if ($metadata.EncodingVerified) { throw 'Unverified occurrence cannot claim general encoding support.' }
            if ($metadata.SourceSHA256 -ine $occurrence.SourceSHA256) { throw 'Replacement metadata/source identity hash mismatch.' }
            if ($occurrence.ReplacementReadiness -ne 'MappingBlocked' -and
                (!$metadata.PSObject.Properties['PixelOffset'] -or $metadata.PixelOffset -lt 0)) {
                throw 'Mapped resource lacks a verified native pixel offset.'
            }
        }
        if ($checkedCandidates.ContainsKey($imagePath)) {
            $hash = $checkedCandidates[$imagePath]
        }
        else {
            $approved = [DqixTextureCatalog]::Read($imagePath)
            $hash = $approved.Hash
            $checkedCandidates[$imagePath] = $hash
        }
        if ($hash -cne $asset.PixelHash) { throw 'Canonical PNG does not preserve approved candidate pixels.' }
    }
    catch { Failure $occurrence.OriginalId $_.Exception.Message }
}
foreach ($asset in $assets) {
    if ($countByAsset.ContainsKey($asset.AssetId) -and $countByAsset[$asset.AssetId] -ne [int]$asset.OccurrenceCount) {
        Failure $asset.AssetId 'Occurrence count mismatch.'
    }
}
$files = @(Get-ChildItem -LiteralPath "$root\textures" -Recurse -File -Filter '*.png')
if ($files.Count -ne $assets.Count) { Failure 'library' 'Canonical PNG count differs from assets manifest.' }
foreach ($required in @('gallery.html','README.md','summary.json','assets.json','occurrences.json','review.csv')) {
    if (!(Test-Path -LiteralPath "$root\$required")) { Failure 'library' "Missing deliverable: $required" }
}
$result = [ordered]@{
    CanonicalPNGs = $assets.Count; SourceOccurrences = $occurrences.Count
    ApprovedCandidateImagesChecked = $checkedCandidates.Count; FailureCount = $failures.Count
    Passed = ($failures.Count -eq 0); FullGameCompletenessAudited = $false
    Failures = @($failures.ToArray())
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$root\validation.json" -Encoding UTF8
$result | Format-List
if ($failures.Count -gt 0) { throw "Curated library validation failed; see $root\validation.json." }
