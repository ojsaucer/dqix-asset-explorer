[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RecoveryDirectory,
    [Parameter(Mandatory=$true)][string]$PriorTransitions,
    [Parameter(Mandatory=$true)][string]$PriorCohort,
    [Parameter(Mandatory=$true)][string]$CensusDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [ValidateRange(1,4480)][int]$FullPriorCohortThreshold=100
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $OutputDirectory){throw 'Validation-input output must be fresh.'}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
function Hash($p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
$transitionPath=Join-Path $RecoveryDirectory 'context-transitions.csv'
$receiptPath=Join-Path $RecoveryDirectory 'completion-receipt.json'
$receipt=Get-Content $receiptPath -Raw|ConvertFrom-Json
$rows=@(Import-Csv $transitionPath)
$gained=@($rows|Where-Object {$_.OldGeometry -ne 'geometry-ready' -and $_.NewGeometry -eq 'geometry-ready'})
if($gained.Count -ne $receipt.NewGeometryGains){throw 'Changed-ready count does not match final recovery receipt.'}
$affected=@(foreach($r in $gained){
    [pscustomobject]@{ContextId=$r.ContextId;Source=$r.Source;OriginalId=$r.OriginalId;BeforeGeometry=$r.OldGeometry;AfterGeometry=$r.NewGeometry;DAEPath=$r.DAE;NativeSHA256=$r.NativeSHA256;Reason=('Current parser verified; former blocker: '+$r.OldMechanism)}
})
$affected|Export-Csv (Join-Path $OutputDirectory 'affected.csv') -NoTypeInformation
$residual=@($rows|Where-Object NewGeometry -NE 'geometry-ready')
if($residual.Count -ne $receipt.RemainingGeometry){throw 'Residual count does not match final recovery receipt.'}
$residual|Export-Csv (Join-Path $OutputDirectory 'residual-queue.csv') -NoTypeInformation
$contexts=@{};foreach($r in (Import-Csv (Join-Path $CensusDirectory 'contexts.csv'))){$contexts[$r.Id]=$r}
$prior=@(Import-Csv $PriorTransitions|Where-Object After -EQ 'geometry-ready')
if($prior.Count -ne 541){throw 'Expected the exact prior 541-context gain cohort.'}
$priorIds=@{};foreach($r in $prior){$priorIds[$r.ContextId]=$r}
$cohort=@(Import-Csv $PriorCohort|Where-Object {$priorIds.ContainsKey($_.ContextId)})
if($cohort.Count -ne $prior.Count){throw 'Prior layout cohort does not cover exactly the 541 prior gains.'}
if(@($gained|Where-Object {$priorIds.ContainsKey($_.ContextId)}).Count){throw 'Prior and current gains overlap.'}
$strata=@($cohort|Group-Object Layout,MaterialCoverage)
$representatives=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach($g in $strata){$representatives[$g.Group[0].ContextId]=$g.Group[0]}
foreach($r in @($cohort|Where-Object Layout -EQ 'POSITION+COLOR')){$representatives[$r.ContextId]=$r}
$selected=if($affected.Count -le $FullPriorCohortThreshold){$cohort}else{@($representatives.Values|Sort-Object ContextId)}
$mode=if($selected.Count -eq $cohort.Count){'all prior541'}else{'stratified prior541 representatives; both absent-UV contexts retained'}
$regression=@(foreach($r in $selected){
    $old=$priorIds[$r.ContextId];$context=$contexts[$r.ContextId]
    if(!$context){throw "Missing exact census context identity: $($r.ContextId)"}
    [pscustomobject]@{ContextId=$r.ContextId;Source=$r.Source;OriginalId=$context.OriginalId;BeforeGeometry='geometry-ready';AfterGeometry='geometry-ready';DAEPath=$r.DAE;NativeSHA256=$r.NativeSHA256;Reason=('Previously verified C2 geometry; regression stratum '+$r.Layout+' / '+$r.MaterialCoverage)}
})
$regression|Export-Csv (Join-Path $OutputDirectory 'prior541-regression.csv') -NoTypeInformation
@($affected)+@($regression)|Export-Csv (Join-Path $OutputDirectory 'm4-contexts.csv') -NoTypeInformation
$strata|ForEach-Object {[pscustomobject]@{Stratum=$_.Name;PriorContexts=$_.Count;Selected=@($_.Group|Where-Object {$representatives.ContainsKey($_.ContextId)}).Count}}|
    Export-Csv (Join-Path $OutputDirectory 'prior541-strata.csv') -NoTypeInformation
$files=@('affected.csv','residual-queue.csv','prior541-regression.csv','m4-contexts.csv','prior541-strata.csv')
$report=[ordered]@{Utc=[DateTime]::UtcNow.ToString('o');ChangedReady=$affected.Count;ResidualGeometry=$residual.Count;Prior541Mode=$mode;Prior541Selected=$regression.Count;FullPriorCohortThreshold=$FullPriorCohortThreshold;CombinedM4Contexts=$affected.Count+$regression.Count;SourceVerificationFailures='Excluded from geometry residual: parent owns the now source-proven 17-context wrapper integration';Rendered='UNTESTED M4';Inputs=@(@{Path=$receiptPath;SHA256=(Hash $receiptPath)},@{Path=$transitionPath;SHA256=(Hash $transitionPath)},@{Path=$PriorTransitions;SHA256=(Hash $PriorTransitions)},@{Path=$PriorCohort;SHA256=(Hash $PriorCohort)});Files=@(foreach($name in $files){$p=Join-Path $OutputDirectory $name;@{Name=$name;Path=$p;SHA256=(Hash $p)}})}
$report|ConvertTo-Json -Depth 7|Set-Content (Join-Path $OutputDirectory 'receipt.json')
$report|ConvertTo-Json -Depth 5
