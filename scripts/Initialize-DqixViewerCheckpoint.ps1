<#
.SYNOPSIS
Creates a fresh private viewer cohort including the owner's reviewed book icon.
.DESCRIPTION
Preserves historical manifests and PNGs. The book uses its original native parts,
exact-pixel deduplication and hash-bound Neutral evidence. This is a new input
lineage, not a refresh of an old pipeline fingerprint or a full coverage claim.
#>
[CmdletBinding()]
param(
    [string]$BaseManifestDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$BaseManifestDirectory){$BaseManifestDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\refined-cohort-20261012\manifests')}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$base=(Resolve-Path -LiteralPath $BaseManifestDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if(Test-Path -LiteralPath $output){throw 'Viewer checkpoint output must be fresh.'}
if($output.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Viewer checkpoint cannot be inside its input.'}
$inputs=@("$base\assets.csv","$base\occurrences.csv","$base\candidates.csv","$base\review.csv",
    "$PSScriptRoot\..\data\dqix-language-evidence.json","$PSScriptRoot\..\data\dqix-context-rules.json",
    "$PSScriptRoot\..\data\dqix-sprite-layout-evidence.json")
$helpers=@('Get-DqixTextureCandidates.ps1','Set-DqixCandidateContext.ps1','Add-DqixReplacementMetadata.ps1',
    'Merge-DqixPrivateCohort.ps1','DqixGraphics.cs','DqixNarc.cs','DqixGraphicsAdmission.ps1','DqixTextureCatalog.cs',
    'Build-DqixTextureLibrary.ps1','Initialize-DqixViewerCheckpoint.ps1')
$before=@{}
foreach($path in $inputs){$before[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
[IO.Directory]::CreateDirectory($output)|Out-Null
$source='data\bin\icon.nsarc > field_satori.spr'
& "$PSScriptRoot\..\Get-DqixTextureCandidates.ps1" -TwoDimensionalOnly -TwoDimensionalSources @($source) -OutputDirectory "$output\book-candidates"|Out-Null
& "$PSScriptRoot\Set-DqixCandidateContext.ps1" -CandidateDirectory "$output\book-candidates" -OutputDirectory "$output\book-context"|Out-Null
& "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -CandidateDirectory "$output\book-context" -OutputDirectory "$output\book-metadata"|Out-Null
$book=@(Import-Csv -LiteralPath "$output\book-metadata\candidates.csv")
if($book.Count -ne 8 -or @($book|Where-Object {$_.Source -cne $source -or $_.Language -ne 'Neutral' -or $_.ReplacementReadiness -ne 'MappedReadOnly'}).Count){
    throw 'Reviewed book did not produce exactly eight source-bound mapped native parts.'
}
& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory $base -CandidateDirectory "$output\book-metadata" `
    -OutputDirectory "$output\cohort" -ReviewedLanguageEvidencePath "$PSScriptRoot\..\data\dqix-language-evidence.json"|Out-Null
$manifests="$output\cohort\manifests"
$assets=@(Import-Csv -LiteralPath "$manifests\assets.csv")
$occurrences=@(Import-Csv -LiteralPath "$manifests\occurrences.csv")
$byId=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$pixelHashes=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$verified=0
foreach($asset in $assets){
    $path=[IO.Path]::GetFullPath((Join-Path $manifests $asset.Path))
    $pixels=[DqixTextureCatalog]::Read($path)
    if($pixels.Width -ne [int]$asset.Width -or $pixels.Height -ne [int]$asset.Height -or
        $pixels.Hash -cne $asset.PixelHash -or !$pixelHashes.Add($pixels.Hash) -or $byId.ContainsKey($asset.AssetId)){
        throw "Viewer canonical image validation failed: $($asset.AssetId)"
    }
    $byId.Add($asset.AssetId,@{Path=$path;Count=0;Expected=[int]$asset.OccurrenceCount})
    $verified++
}
foreach($occurrence in $occurrences){
    if(!$byId.ContainsKey($occurrence.AssetId)){throw 'Viewer occurrence refers to an absent canonical asset.'}
    $info=$byId[$occurrence.AssetId]
    if([IO.Path]::GetFullPath((Join-Path $manifests $occurrence.CanonicalPath)) -ine $info.Path){
        throw 'Viewer occurrence canonical path differs from its asset.'
    }
    $info.Count++
}
foreach($info in $byId.Values){if($info.Count -ne $info.Expected){throw 'Viewer per-asset occurrence count differs.'}}
foreach($path in $inputs){if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $before[$path]){throw 'A historical input changed during viewer checkpoint creation.'}}
$summary=Get-Content -LiteralPath "$manifests\summary.json" -Raw|ConvertFrom-Json
$summary.ArtifactValidated=$true
$summary|ConvertTo-Json -Depth 10|Set-Content -LiteralPath "$manifests\summary.json" -Encoding UTF8
$fingerprints=@()
foreach($name in $helpers){
    $path=$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })
    $fingerprints+=@{RelativePath=$name;SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
$manifestHashes=@()
foreach($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json')){
    $path=Join-Path $manifests $name
    $manifestHashes+=@{Name=$name;SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
$checkpoint=[ordered]@{
    SchemaVersion=1;Status='validated';CreatedAtUTC=[DateTimeOffset]::UtcNow.ToString('o')
    ManifestDirectory=$manifests;CanonicalAssets=$verified;Occurrences=$occurrences.Count
    ArtifactValidated=$true;CoverageAudited=$false;FullyExported=$false
    PublicationPerformed=$false;Inputs=$before;Helpers=$fingerprints;Manifests=$manifestHashes
    BookReview='Owner confirmed no text; exact source hash and native parts retained.'
    Note='Private viewer lineage. Historical coverage remains preserved separately; no new full-cohort coverage audit is claimed.'
}
$checkpoint|ConvertTo-Json -Depth 12|Set-Content -LiteralPath "$output\viewer-checkpoint.json" -Encoding UTF8
$checkpoint
