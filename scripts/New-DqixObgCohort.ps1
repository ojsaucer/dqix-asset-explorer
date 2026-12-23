<#
.SYNOPSIS
Integrates explicitly reviewed OBG tile candidates into a fresh private cohort.
.DESCRIPTION
All sources remain visible in a separate inspection index. Non-English and
unreviewed tiles remain withheld, with their candidate and review rows retained.
The prepared data root must be supplied explicitly; it is bound to the complete
268-source map index that the viewer checkpoint validates.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CandidateDirectory,
    [Parameter(Mandatory=$true)][string]$ReviewPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true)][string]$SourceRoot,
    [string]$BaseManifestDirectory
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$BaseManifestDirectory){$BaseManifestDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\binding-review-integration-final-20261013\cohort\manifests')}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
$inputRoot=(Resolve-Path $CandidateDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $output){throw 'OBG cohort output must be fresh.'}
$review=Get-Content $ReviewPath -Raw|ConvertFrom-Json
if($review.SchemaVersion -ne 1 -or $review.Sources.Count -ne 268){throw 'Complete source-context review is required.'}
$sources=@(Import-Csv "$inputRoot\obg-sources.csv")
# This development cohort writes the complete 268-source map index, so the
# viewer checkpoint needs the explicit prepared data root that contains every
# indexed source. Do not infer it from the process current directory.
$SourceRoot=(Resolve-Path -LiteralPath $SourceRoot).Path
if($sources.Count -ne 268){throw 'OBG cohort requires the complete 268-source map index.'}
$decisions=@{}
foreach($decision in $review.Sources){
    if($decisions.ContainsKey($decision.Source) -or $decision.SourceSHA256 -notmatch '^[a-f0-9]{64}$' -or
        $decision.Language -notin @('Neutral','English','jp','Unknown') -or !$decision.Evidence -or
        !$decision.FullNativeContextInspected){throw 'Invalid or duplicate OBG context decision.'}
    $decisions[$decision.Source]=$decision
}
foreach($source in $sources){
    $sourcePath=if([IO.Path]::IsPathRooted([string]$source.SourcePath)){
        if([string]$source.SourcePath -notmatch '^[A-Za-z]:[\\/]'){throw 'Legacy OBG SourcePath must be a fully qualified local drive path.'}
        $path=Get-DqixLocalPath $source.SourcePath
        if(!(Test-DqixInside $path $SourceRoot)){throw 'Legacy OBG source escapes the explicit prepared data root.'}
        $path
    } else {
        Resolve-DqixSafeRelativePath $SourceRoot $source.SourcePath 'OBG SourcePath'
    }
    if(!$decisions.ContainsKey($source.Source) -or
        $decisions[$source.Source].SourceSHA256 -cne $source.SourceSHA256 -or
        (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash -ine $source.SourceSHA256){throw 'OBG review source identity changed.'}
    $source.Language=$decisions[$source.Source].Language
    $source.Disposition=if($source.Language -in @('Neutral','English')){'native-tiles-reviewed'}else{'inspection-only-language-excluded'}
}
[IO.Directory]::CreateDirectory($output)|Out-Null
$policy=Get-Content "$PSScriptRoot\..\data\dqix-language-evidence.json" -Raw|ConvertFrom-Json
$existing=@{};foreach($a in $policy.Approvals){$existing[$a.Source]=$true}
$approvals=@(foreach($decision in $review.Sources){
    if($decision.Language -notin @('Neutral','English')){continue}
    if($existing.ContainsKey($decision.Source)){throw 'OBG approval already exists; explicit reconciliation required.'}
    [pscustomobject]@{Source=$decision.Source;SourceSHA256=$decision.SourceSHA256;Language=$decision.Language
        Evidence=$decision.Evidence;ReviewedBy=$review.ReviewedBy;FullNativeContextInspected=$true}
})
$policy.Approvals=@($policy.Approvals)+$approvals
$policy|ConvertTo-Json -Depth 30|Set-Content "$output\language-evidence.json" -Encoding UTF8
function RunStage([string]$Script,[string[]]$Arguments){
    & (Join-Path $PSHOME 'powershell.exe') -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $Script) @Arguments
    if($LASTEXITCODE -ne 0){throw "OBG stage failed: $Script ($LASTEXITCODE)"}
}
RunStage 'Set-DqixCandidateContext.ps1' @('-CandidateDirectory',$inputRoot,'-OutputDirectory',"$output\context",'-LanguageEvidencePath',"$output\language-evidence.json",'-RulesPath',"$PSScriptRoot\..\data\dqix-context-rules.json")
RunStage 'Add-DqixReplacementMetadata.ps1' @('-CandidateDirectory',"$output\context",'-OutputDirectory',"$output\metadata")
$rows=@(Import-Csv "$output\metadata\candidates.csv")
$approved=[Collections.Generic.List[object]]::new()
$withheld=[Collections.Generic.List[object]]::new()
foreach($row in $rows){
    $decision=$decisions[$row.Source]
    if($row.ReplacementReadiness -cne 'MappedReadOnly'){throw 'OBG native metadata failed validation.'}
    if($decision.Language -in @('Neutral','English')){
        if($row.Language -cne $decision.Language){throw 'OBG approval not applied.'}
        $approved.Add($row)
    }else{
        $row.Language=$decision.Language;$row.LanguageEvidence=$decision.Evidence
        $withheld.Add($row)
    }
}
[IO.Directory]::CreateDirectory("$output\approved")|Out-Null
$approved|Export-Csv "$output\approved\candidates.csv" -NoTypeInformation -Encoding UTF8
RunStage 'Merge-DqixPrivateCohort.ps1' @('-BaseManifestDirectory',$BaseManifestDirectory,'-CandidateDirectory',"$output\approved",'-OutputDirectory',"$output\cohort")
$manifests="$output\cohort\manifests"
if($withheld.Count -gt 0){
    $withheld|Export-Csv "$output\withheld-candidates.csv" -NoTypeInformation -Encoding UTF8
    $all=@(Import-Csv "$manifests\candidates.csv") + @($withheld.ToArray())
    $all|Export-Csv "$manifests\candidates.csv" -NoTypeInformation -Encoding UTF8
    $reviews=[Collections.Generic.List[object]]::new()
    foreach($old in (Import-Csv "$manifests\review.csv")){$reviews.Add($old)}
    $columns=@($reviews[0].PSObject.Properties.Name)
    foreach($row in $withheld){
        $item=[ordered]@{};foreach($column in $columns){$item[$column]=if($row.PSObject.Properties[$column]){$row.$column}else{''}}
        $item.Reason=if($row.Language -eq 'jp'){'non-English-excluded'}else{'language-unknown-review'}
        $item.Detail=$row.LanguageEvidence;$reviews.Add([pscustomobject]$item)
    }
    $reviews|Export-Csv "$manifests\review.csv" -NoTypeInformation -Encoding UTF8
}
$sources|Export-Csv "$manifests\obg-sources.csv" -NoTypeInformation -Encoding UTF8
$summary=Get-Content "$manifests\summary.json" -Raw|ConvertFrom-Json
$summary.CandidateRows=[int]$summary.CandidateRows+$withheld.Count
$summary.ReviewRows=[int]$summary.ReviewRows+$withheld.Count
$summary|Add-Member -NotePropertyName ObgSources -NotePropertyValue $sources.Count
$summary|Add-Member -NotePropertyName ObgNativeTargets -NotePropertyValue $rows.Count
$summary|Add-Member -NotePropertyName ObgWithheldTargets -NotePropertyValue $withheld.Count
$summary|ConvertTo-Json -Depth 10|Set-Content "$manifests\summary.json" -Encoding UTF8
RunStage 'New-DqixViewerCheckpoint.ps1' @('-ManifestDirectory',$manifests,'-BaselineManifestDirectory',$BaseManifestDirectory,'-SourceRoot',$SourceRoot,'-OutputDirectory',"$output\checkpoint")
