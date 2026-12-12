<#
.SYNOPSIS
Adds reviewed native candidates to a private manifest view without duplicating PNGs.
.DESCRIPTION
Keeps all existing images and source occurrences. Pixel hashes are followed by exact
RGBA equality checks. Only genuinely new images enter a small separate library.
Specific disproven historical reviews are retained in a supersession report, not
silently discarded. All other reviews remain active. No upload or release move.
ReviewedLanguageEvidencePath explicitly permits replacing an unadmitted Unknown
candidate with identical native pixels and a hash-bound English/Neutral review.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$BaseManifestDirectory,
    [Parameter(Mandatory=$true)][string]$CandidateDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$ReviewedLanguageEvidencePath,
    [switch]$StreamingAdditive
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if($StreamingAdditive){
    & "$PSScriptRoot\Merge-DqixAdditiveCohort.ps1" -BaseManifestDirectory $BaseManifestDirectory -CandidateDirectory $CandidateDirectory `
        -OutputDirectory $OutputDirectory -ReviewedLanguageEvidencePath $ReviewedLanguageEvidencePath
    return
}
Add-Type -AssemblyName System.Drawing
if(!('DqixTextureCatalog' -as [type])){Add-Type -Path "$PSScriptRoot\DqixExportRules.cs","$PSScriptRoot\DqixTextureCatalog.cs" -ReferencedAssemblies @('System.Drawing',[System.Management.Automation.PSObject].Assembly.Location)}
$base=(Resolve-Path -LiteralPath $BaseManifestDirectory).Path
$inputRoot=(Resolve-Path -LiteralPath $CandidateDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory)
function Manifest-Path([string]$Root,[string]$Path){
    if([IO.Path]::IsPathRooted($Path)){return [IO.Path]::GetFullPath($Path)}
    return [IO.Path]::GetFullPath((Join-Path $Root $Path))
}
function Identity($row){return $row.Source+[char]0+$row.SourcePath+[char]0+$row.SourceTexture+[char]0+$row.Palette+[char]0+$row.OriginalId}
if(Test-Path -LiteralPath $output){throw 'Private cohort output must be fresh.'}
if($output.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase) -or
    $output.StartsWith($inputRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Private cohort output cannot be inside an input.'}
$inputs=@("$base\assets.csv","$base\occurrences.csv","$base\candidates.csv","$base\review.csv","$inputRoot\candidates.csv")
$languageApprovals=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
if($ReviewedLanguageEvidencePath){
    $ReviewedLanguageEvidencePath=(Resolve-Path -LiteralPath $ReviewedLanguageEvidencePath).Path
    $inputs+= $ReviewedLanguageEvidencePath
    $languageEvidence=Get-Content -LiteralPath $ReviewedLanguageEvidencePath -Raw|ConvertFrom-Json
    if($languageEvidence.SchemaVersion -ne 1){throw 'Invalid reviewed-language evidence schema.'}
    foreach($approval in $languageEvidence.Approvals){
        if(!$approval.Source -or $approval.SourceSHA256 -notmatch '^[0-9a-fA-F]{64}$' -or
            $approval.Language -notin @('Neutral','English') -or !$approval.Evidence -or
            $languageApprovals.ContainsKey($approval.Source)){throw 'Invalid or duplicate reviewed-language approval.'}
        $languageApprovals.Add($approval.Source,$approval)
    }
}
$hashes=@{}
foreach($path in $inputs){$hashes[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
$assets=[Collections.Generic.List[object]]::new()
$byHash=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$oldPaths=@{}
foreach($asset in (Import-Csv -LiteralPath "$base\assets.csv")){
    if($byHash.ContainsKey($asset.PixelHash)){throw 'Base manifests contain duplicate canonical pixel hashes.'}
    $asset.Path=Manifest-Path $base $asset.Path
    $asset.ThumbnailPath=Manifest-Path $base $asset.ThumbnailPath
    if(!(Test-Path -LiteralPath $asset.Path -PathType Leaf)){throw 'Existing canonical PNG is missing.'}
    $oldPaths[$asset.AssetId]=$asset.Path
    $assets.Add($asset);$byHash.Add($asset.PixelHash,$asset)
}
$baseAssetCount=$assets.Count
$occurrences=[Collections.Generic.List[object]]::new()
$occurrenceIdentities=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($row in (Import-Csv -LiteralPath "$base\occurrences.csv")){
    if(!$oldPaths.ContainsKey($row.AssetId)){throw 'Base occurrence points to an absent asset.'}
    $row.CanonicalPath=$oldPaths[$row.AssetId]
    $occurrences.Add($row)
    $null=$occurrenceIdentities.Add((Identity $row))
}
$baseOccurrenceCount=$occurrences.Count
$rows=@(Import-Csv -LiteralPath "$inputRoot\candidates.csv")
$baseCandidates=@(Import-Csv -LiteralPath "$base\candidates.csv")
$candidateByIdentity=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach($row in $baseCandidates){
    if($candidateByIdentity.ContainsKey((Identity $row))){throw 'Base candidates contain a duplicate identity.'}
    $candidateByIdentity.Add((Identity $row),$row)
}
$replacements=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$replacedCandidates=[Collections.Generic.List[object]]::new()
foreach($row in $rows){
    $identity=Identity $row
    if($candidateByIdentity.ContainsKey($identity)){
        $prior=$candidateByIdentity[$identity]
        if(!$languageApprovals.ContainsKey($row.Source) -or $prior.Language -ne 'Unknown' -or
            $occurrenceIdentities.Contains($identity) -or $replacements.ContainsKey($identity)){
            throw 'Supplement duplicates an existing candidate identity; explicit reviewed-language replacement is required.'
        }
        $approval=$languageApprovals[$row.Source]
        if($row.SourceSHA256 -ine $approval.SourceSHA256 -or $prior.SourceSHA256 -ine $approval.SourceSHA256 -or
            $row.Language -cne $approval.Language -or !$row.LanguageEvidence.Contains($approval.Evidence) -or
            (Get-FileHash -LiteralPath $row.SourcePath -Algorithm SHA256).Hash -ine $approval.SourceSHA256){
            throw 'Reviewed-language replacement differs from source-bound evidence.'
        }
        foreach($field in @('Kind','Layout','PaletteSource','PalettePath','Bindings')){
            if($row.$field -cne $prior.$field){throw "Reviewed-language replacement changes native $field."}
        }
        $oldPixels=[DqixTextureCatalog]::Read((Manifest-Path $base $prior.ImagePath))
        $newPixels=[DqixTextureCatalog]::Read((Manifest-Path $inputRoot $row.ImagePath))
        if(![DqixTextureCatalog]::Equal($oldPixels,$newPixels)){throw 'Reviewed-language replacement changes native pixels.'}
        $replacements.Add($identity,$row)
        $replacedCandidates.Add($prior)
    }
}
$newRows=[Collections.Generic.List[object]]::new()
$aliases=[Collections.Generic.List[object]]::new()
$approvedSources=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach($row in $rows){
    if($row.Language -notin @('English','Neutral') -or $row.ReplacementReadiness -ne 'MappedReadOnly'){
        throw 'Supplement must contain only reviewed, read-only-mapped candidates.'
    }
    $native=$row.ReplacementMetadata|ConvertFrom-Json
    if($row.SourceSHA256 -notmatch '^[0-9a-fA-F]{64}$' -or
        (Get-FileHash -LiteralPath $row.SourcePath -Algorithm SHA256).Hash -ine $row.SourceSHA256 -or
        $native.SourceSHA256 -ine $row.SourceSHA256 -or $native.Source -cne $row.Source -or $native.EncodingVerified){
        throw 'Supplement source identity or read-only native proof differs.'
    }
    $image=Manifest-Path $inputRoot $row.ImagePath
    $row.ImagePath=$image
    $pixels=[DqixTextureCatalog]::Read($image)
    $development=$row.Source -match '(?i)(?:^|[\\/])\.svn(?:[\\/]|$)|\.svn-base(?: > |$)'
    if($development -and !$byHash.ContainsKey($pixels.Hash)){
        throw 'Development-only unique images cannot enter the runtime cohort.'
    }
    $approvedSources[$row.Source]=$row.SourceSHA256
    if($byHash.ContainsKey($pixels.Hash)){
        $asset=$byHash[$pixels.Hash]
        $canonical=[DqixTextureCatalog]::Read($asset.Path)
        if(![DqixTextureCatalog]::Equal($pixels,$canonical)){throw 'Pixel-hash collision cannot be deduplicated.'}
        $occurrence=$row.PSObject.Copy()
        $occurrence|Add-Member -NotePropertyName AssetId -NotePropertyValue $asset.AssetId -Force
        $occurrence|Add-Member -NotePropertyName CanonicalPath -NotePropertyValue $asset.Path -Force
        $occurrence|Add-Member -NotePropertyName NamespaceId -NotePropertyValue $row.OriginalId -Force
        $occurrence|Add-Member -NotePropertyName DevelopmentCopy -NotePropertyValue ([string]$development) -Force
        $occurrences.Add($occurrence);$aliases.Add($occurrence)
        $asset.OccurrenceCount=[string]([int]$asset.OccurrenceCount+1)
        $asset.Tags=(@(($asset.Tags -split ';')+$row.Category)|Where-Object {$_}|Sort-Object -Unique)-join ';'
    }else{$newRows.Add($row)}
}
[IO.Directory]::CreateDirectory("$output\inputs")|Out-Null
if($newRows.Count -gt 0){
    $newRows|Export-Csv -LiteralPath "$output\inputs\new-images.csv" -NoTypeInformation -Encoding UTF8
    & "$PSScriptRoot\Build-DqixTextureLibrary.ps1" -CandidatePath "$output\inputs\new-images.csv" -OutputDirectory "$output\supplement"|Out-Null
    & "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory "$output\supplement"|Out-Null
    foreach($asset in (Import-Csv -LiteralPath "$output\supplement\assets.csv")){
        $asset.Path=[IO.Path]::GetFullPath((Join-Path "$output\supplement" $asset.Path))
        $asset.ThumbnailPath=[IO.Path]::GetFullPath((Join-Path "$output\supplement" $asset.ThumbnailPath))
        if($oldPaths.ContainsKey($asset.AssetId) -or $byHash.ContainsKey($asset.PixelHash)){throw 'New canonical identity collides with base.'}
        $oldPaths[$asset.AssetId]=$asset.Path;$assets.Add($asset);$byHash.Add($asset.PixelHash,$asset)
    }
    foreach($row in (Import-Csv -LiteralPath "$output\supplement\occurrences.csv")){
        $row.CanonicalPath=$oldPaths[$row.AssetId];$occurrences.Add($row)
    }
}
if($occurrences.Count -ne $baseOccurrenceCount+$rows.Count){throw 'Supplement occurrence accounting differs.'}
$reviews=[Collections.Generic.List[object]]::new()
$superseded=[Collections.Generic.List[object]]::new()
foreach($review in (Import-Csv -LiteralPath "$base\review.csv")){
    $resolved=$false
    if($replacements.ContainsKey((Identity $review)) -and $review.Reason -eq 'language-unknown-review' -and
        $review.SourceSHA256 -ieq $replacements[(Identity $review)].SourceSHA256){
        $resolved=$true
    }elseif($languageApprovals.ContainsKey($review.Source) -and $approvedSources.ContainsKey($review.Source) -and
        $review.Reason -eq 'collector-review' -and
        $review.Detail -eq 'Book-cover markings remain unapproved for language neutrality; runtime context alone does not establish language.' -and
        (Get-FileHash -LiteralPath $review.SourcePath -Algorithm SHA256).Hash -ieq $languageApprovals[$review.Source].SourceSHA256){
        $resolved=$true
    }elseif($approvedSources.ContainsKey($review.Source) -and
        $review.Detail -match 'Wide v4 SPR part .*ordering.*unverified|Deferred existing 2D source failure:.*Unsupported sprite part exponent|^No evidenced palette for every tile in the native sheet; blanket bank variants excluded\.$'){
        $resolved=$true
    }elseif($review.Source -in @('data\ani\bg_qm.pac','data\menu\bg_lv5.pac') -and
        $review.Detail -match 'Unsupported PAC filename encoding'){
        $memberPrefix=$review.Source+'::'
        $resolved=@($rows|Where-Object {$_.Source.StartsWith($memberPrefix,[StringComparison]::Ordinal)}).Count -gt 0
    }
    if($resolved){
        $superseded.Add(@{OriginalReview=$review;Disposition='Superseded only by verified native source recovery/layout/palette or explicit hash-bound language review; historical evidence preserved.'})
    }else{$reviews.Add($review)}
}
$candidates=[Collections.Generic.List[object]]::new()
$identities=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($row in $baseCandidates){
    $identity=Identity $row
    if($replacements.ContainsKey($identity)){$candidates.Add($replacements[$identity])}else{$candidates.Add($row)}
    $null=$identities.Add($identity)
}
foreach($row in $rows){
    $identity=Identity $row
    if($replacements.ContainsKey($identity)){continue}
    if(!$identities.Add($identity)){throw 'Supplement duplicates an existing candidate identity; explicit replacement is required.'}
    $candidates.Add($row)
}
[IO.Directory]::CreateDirectory("$output\manifests")|Out-Null
$view=[Uri]::new("$output\manifests\")
function View-Path([string]$Path){return [Uri]::UnescapeDataString($view.MakeRelativeUri([Uri]::new($Path)).ToString()).Replace('/','\')}
foreach($asset in $assets){$asset.Path=View-Path $asset.Path;$asset.ThumbnailPath=View-Path $asset.ThumbnailPath}
foreach($row in $occurrences){$row.CanonicalPath=View-Path $row.CanonicalPath}
$assets|Export-Csv -LiteralPath "$output\manifests\assets.csv" -NoTypeInformation -Encoding UTF8
$occurrences|Export-Csv -LiteralPath "$output\manifests\occurrences.csv" -NoTypeInformation -Encoding UTF8
$candidates|Export-Csv -LiteralPath "$output\manifests\candidates.csv" -NoTypeInformation -Encoding UTF8
$reviews|Export-Csv -LiteralPath "$output\manifests\review.csv" -NoTypeInformation -Encoding UTF8
$superseded.ToArray()|ConvertTo-Json -Depth 15|Set-Content -LiteralPath "$output\superseded-review.json" -Encoding UTF8
ConvertTo-Json -InputObject $replacedCandidates.ToArray() -Depth 15|Set-Content -LiteralPath "$output\superseded-candidates.json" -Encoding UTF8
$countByAsset=@{}
foreach($row in $occurrences){if(!$countByAsset.ContainsKey($row.AssetId)){$countByAsset[$row.AssetId]=0};$countByAsset[$row.AssetId]++}
foreach($asset in $assets){if([int]$asset.OccurrenceCount -ne $countByAsset[$asset.AssetId]){throw 'Combined per-asset occurrence count mismatch.'}}
foreach($path in $inputs){if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $hashes[$path]){throw 'An input manifest changed during private cohort merge.'}}
$summary=[ordered]@{SchemaVersion=2;CanonicalAssets=$assets.Count;Occurrences=$occurrences.Count
    ExactDuplicatesMerged=$occurrences.Count-$assets.Count;BaseCanonicalAssets=$baseAssetCount
    NewCanonicalAssets=$assets.Count-$baseAssetCount;NewOccurrences=$rows.Count;ExistingImageAliases=$aliases.Count
    SupersededReviewRows=$superseded.Count;ReviewRows=$reviews.Count;CandidateRows=$candidates.Count
    ReviewedLanguageCandidatesReplaced=$replacedCandidates.Count
    UnclassifiedAssets=@($assets|Where-Object Category -eq 'Unclassified').Count
    ArtifactValidated=$false;SupplementArtifactValidated=$true;CoverageAudited=$false;FullyExported=$false
    PublicPublicationAuthorized=$false;PublicationPerformed=$false;BaseInputs=$hashes
    Note='Manifest union referencing preserved PNGs; no existing image moves or copies. Context validation and corrected cohort audit remain separate gates.'}
$summary|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$output\manifests\summary.json" -Encoding UTF8
$summary|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$output\merge.json" -Encoding UTF8
$summary
