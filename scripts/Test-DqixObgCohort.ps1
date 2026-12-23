<#
.SYNOPSIS
Checks complete OBG target accounting, admissions and exclusions in a fresh cohort.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$ReviewPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $output){throw 'Cohort verification output must be fresh.'}
$checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw|ConvertFrom-Json
if($checkpoint.Status -ne 'validated' -or !$checkpoint.ArtifactValidated){throw 'Validated checkpoint required.'}
$root=$checkpoint.ManifestDirectory
foreach($manifest in $checkpoint.Manifests){
    if((Get-FileHash -LiteralPath (Join-Path $root $manifest.Name) -Algorithm SHA256).Hash -ine $manifest.SHA256){
        throw 'Checkpoint manifest bytes changed.'
    }
}
$decisions=@{}
foreach($decision in (Get-Content $ReviewPath -Raw|ConvertFrom-Json).Sources){$decisions.Add($decision.Source,$decision)}
$sources=@{}
foreach($source in (Import-Csv "$root\obg-sources.csv")){
    $decision=$decisions[$source.Source]
    if(!$decision -or $source.SourceSHA256 -cne $decision.SourceSHA256 -or $source.Language -cne $decision.Language){
        throw 'Source index differs from reviewed context.'
    }
    $sources.Add($source.Source,@{Row=$source;Tiles=[bool[]]::new([int]$source.TileCount);Candidates=0;Occurrences=0;Reviews=0})
}
if($sources.Count -ne 268){throw 'OBG source coverage incomplete.'}
$candidateKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$approvedKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$withheldKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$targetCount=0
foreach($row in (Import-Csv "$root\candidates.csv")){
    if($row.Kind -ne 'obg-tile'){continue}
    $source=$sources[$row.Source]
    if(!$source){throw 'Unindexed OBG candidate.'}
    $native=$row.ReplacementMetadata|ConvertFrom-Json
    $index=[int]$native.TileIndex
    if($index -lt 0 -or $index -ge $source.Tiles.Length -or $source.Tiles[$index] -or
        $native.PixelOffset -ne 40+32*$index -or $native.PixelLength -ne 32 -or
        $native.Width -ne 8 -or $native.Height -ne 8 -or
        $native.PaletteOffset -ne 8 -or $native.PaletteLength -ne 32 -or
        $native.EncodingVerified -or $native.AssembledPreviewIsReplacementAsset -or
        $row.SourceSHA256 -cne $source.Row.SourceSHA256 -or $native.SourceSHA256 -cne $source.Row.SourceSHA256 -or
        $row.SourcePath -cne $source.Row.SourcePath -or $row.OriginalId -cne $source.Row.OriginalId -or
        $row.ReplacementReadiness -cne 'MappedReadOnly' -or $row.Language -cne $source.Row.Language){
        throw 'Invalid, duplicated or unreviewed native tile candidate.'
    }
    $source.Tiles[$index]=$true;$source.Candidates++;$targetCount++
    $key=$row.Source+[char]0+$row.SourceTexture+[char]0+$row.OriginalId
    if(!$candidateKeys.Add($key)){throw 'Duplicate OBG candidate identity.'}
    if($row.Language -in @('Neutral','English')){$null=$approvedKeys.Add($key)}else{$null=$withheldKeys.Add($key)}
}
$remaining=[Collections.Generic.HashSet[string]]::new($approvedKeys,[StringComparer]::Ordinal)
foreach($row in (Import-Csv "$root\occurrences.csv")){
    if($row.Kind -ne 'obg-tile'){continue}
    $key=$row.Source+[char]0+$row.SourceTexture+[char]0+$row.OriginalId
    if(!$remaining.Remove($key) -or $row.SourceSHA256 -cne $sources[$row.Source].Row.SourceSHA256 -or
        $row.Language -notin @('Neutral','English')){throw 'Unexpected, duplicate or excluded OBG occurrence.'}
    $sources[$row.Source].Occurrences++
}
if($remaining.Count){throw 'Reviewed OBG targets lack native occurrences.'}
$remaining=[Collections.Generic.HashSet[string]]::new($withheldKeys,[StringComparer]::Ordinal)
foreach($row in (Import-Csv "$root\review.csv")){
    if($row.Kind -ne 'obg-tile'){continue}
    $key=$row.Source+[char]0+$row.SourceTexture+[char]0+$row.OriginalId
    if(!$remaining.Remove($key) -or $row.Reason -notin @('non-English-excluded','language-unknown-review')){
        throw 'Unexpected or unexplained OBG review target.'
    }
    $sources[$row.Source].Reviews++
}
if($remaining.Count){throw 'Withheld OBG targets lack explicit review records.'}
foreach($source in $sources.Values){
    if($source.Candidates -ne $source.Tiles.Length -or
        $source.Occurrences+$source.Reviews -ne $source.Tiles.Length){throw 'OBG source native coverage incomplete.'}
}
if($targetCount -ne 97930){throw 'OBG total target census differs.'}
[IO.Directory]::CreateDirectory($output)|Out-Null
$sources.Values|ForEach-Object {[pscustomobject]@{Source=$_.Row.Source;Language=$_.Row.Language
    NativeTargets=$_.Candidates;Admitted=$_.Occurrences;Withheld=$_.Reviews}}|
    Sort-Object Source|Export-Csv "$output\sources.csv" -NoTypeInformation -Encoding UTF8
[ordered]@{Status='passed';Sources=$sources.Count;NativeTargets=$targetCount
    AdmittedTargets=$approvedKeys.Count;WithheldTargets=$withheldKeys.Count
    UnexplainedTargets=0;AssembledPreviewsAdmitted=0;Checkpoint=$CheckpointPath}|
    ConvertTo-Json|Set-Content "$output\summary.json" -Encoding UTF8
Get-Content "$output\summary.json" -Raw
