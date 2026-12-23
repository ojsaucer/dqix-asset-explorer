<# ROM-free helper contracts only; does not launch a candidate or measure a real cohort. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$script:checks=0
function Check([bool]$Value,[string]$Name){if(!$Value){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Reject([scriptblock]$Action,[string]$Name){$rejected=$false;try{& $Action}catch{$rejected=$true};Check $rejected $Name}
$path=Join-Path $PSScriptRoot 'Measure-DqixCandidatePerformance.ps1'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
Check ($errors.Count -eq 0) 'performance harness parses without errors'
$functions=@('Full-Path','Find-SearchQuery','Diagnostics-Start','Diagnostics-Delta','Set-SearchAndWait','Assert-Nonoverlap','Test-CacheSequence','Assert-StartupCacheInput','Assert-StartupCacheState','Write-Utf8Json','New-WorkerEvidence','Save-WorkerEvidence','Set-WorkerPhase','Fail-WorkerEvidence','Invoke-ObservedOperation','Read-ObservedSamples','Value-At','Max-Property','Max-SampleMilliseconds','Get-NavigationBudgetChecks')
foreach($name in $functions){
    $node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true)
    if($null -eq $node){throw "Missing helper: $name"}
    . ([scriptblock]::Create($node.Extent.Text))
}
$script:repo=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\')
$script:timeout=1
$root=Join-Path $env:LOCALAPPDATA ('Temp\opencode\performance-contract-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
Assert-Nonoverlap @{App=(Join-Path $root 'app');Data=(Join-Path $root 'data');Cache=(Join-Path $root 'cache');Output=(Join-Path $root 'output')}
Check $true 'distinct external sibling roots accepted without creating them'
Reject {Assert-Nonoverlap @{App=(Join-Path $root 'same');Cache=(Join-Path $root 'same')}} 'equal roots rejected'
Reject {Assert-Nonoverlap @{App=(Join-Path $root 'app');Cache=(Join-Path $root 'app\nested')}} 'cache inside app rejected'
Reject {Assert-Nonoverlap @{Data=(Join-Path $root 'data\nested');Output=(Join-Path $root 'data')}} 'output containing data rejected'
Reject {Assert-Nonoverlap @{Cache=$PSScriptRoot}} 'repository overlap rejected'
Reject {Assert-Nonoverlap @{Cache=(Split-Path $PSScriptRoot -Parent)}} 'mutable root containing repository rejected'
Check (!(Test-CacheSequence @())) 'zero cache samples cannot pass'
Check (!(Test-CacheSequence @(1,1))) 'two cache samples cannot pass'
Check (Test-CacheSequence @(1,1,1)) 'three stable cache samples pass'
Check (!(Test-CacheSequence @(1,2,3))) 'strict growth rejected'
Check (!(Test-CacheSequence @(9,1,2,3))) 'later strict-growth triple is not ignored'
Check (!(Test-CacheSequence @(1,2,2))) 'net growth with a flat tail is rejected'
Check (!(Test-CacheSequence @(1,2,2,3))) 'growth after a flat step is rejected'
Check (!(Test-CacheSequence @(2,1,2))) 'any adjacent increase is rejected even without a strict triple'
Check (Test-CacheSequence @(3,2,1,1)) 'non-growing sequence accepted'
Assert-StartupCacheInput 'cold' 0;Assert-StartupCacheInput 'warm' 1
Assert-StartupCacheState 'cold' 'cold';Assert-StartupCacheState 'warm' 'warm'
Check $true 'cold empty/warm populated inputs and matching helper states accepted'
Reject {Assert-StartupCacheInput 'cold' 1} 'cold populated startup cache refused'
Reject {Assert-StartupCacheInput 'warm' 0} 'warm empty startup cache refused'
Reject {Assert-StartupCacheState 'warm' 'cold'} 'warm label cannot hide a cold helper result'
Reject {Assert-StartupCacheState 'cold' 'warm'} 'cold label cannot hide a warm helper result'
Reject {Assert-StartupCacheState 'warm' ''} 'missing helper cache state refused'
$library=[pscustomobject]@{Items=@(1..6|ForEach-Object {[pscustomobject]@{Name=$(if($_ -le 3){'common alpha'}else{'common bravo'});SearchText='common';Id="id-$_"}})}
$library|Add-Member ScriptMethod Filter {param($query) return @($this.Items|Where-Object {$_.Name.ToLowerInvariant().Contains($query)})}
$query=Find-SearchQuery $library
Check ($query.Query -eq 'alpha' -and $query.ExpectedMatches -eq 3) 'query selection skips whole-catalog matches and chooses a representative multi-match token'
$single=[pscustomobject]@{Items=@([pscustomobject]@{Name='single';SearchText='single';Id='id'})}
$single|Add-Member ScriptMethod Filter {param($query) return @($this.Items)}
Reject {Find-SearchQuery $single} 'single-result fallback is refused'
$before=Diagnostics-Start
$delta=Diagnostics-Delta $before
Check ($delta.ProcessCpuMs -ge 0 -and $delta.GCCollections.Count -eq 3 -and @($delta.GCCollections|Where-Object {$_ -lt 0}).Count -eq 0) 'diagnostics report process CPU and all three GC generation deltas'
$script:testViewer=[pscustomobject]@{CompletedSearchGeneration=[long]7;VisibleResultCount=3;PageReady=$true}
$search=[pscustomobject]@{Text='old'}
function Pump-Ready([scriptblock]$Ready,[string]$Name,[int]$Seconds){
    Check (!(& $Ready)) 'stale equal result count cannot satisfy search readiness'
    $script:testViewer.CompletedSearchGeneration++
    Check (& $Ready) 'new completed generation with expected count satisfies search readiness'
}
Set-SearchAndWait $script:testViewer $search 'alpha' 3 'synthetic readiness'
Check ($search.Text -eq 'alpha') 'search helper sets the measured query'
$source=[IO.File]::ReadAllText($path)
Check ($source.Contains("[ValidateRange(3,10)][int]`$WarmSamples") -and $source.Contains('WarmSearchMs = 500')) 'minimum three warm cycles and unchanged 500 ms search budget retained'
Check ($source.Contains('$sample.SampleIndex, $sample.CacheState')) 'summary identifies sample index rather than repeating cache state'
Check ($source.Contains('$cacheSequence = @($warms | ForEach-Object { [long]$_.Cache.StartupCacheBytes })') -and $source.Contains('Startup application-cache bytes only')) 'cache-growth check uses the startup cache, not per-worker selection/model artifacts'
function NavigationFixture([string]$State){
    return [pscustomobject]@{CacheState=$State;Catalog=@{SearchExpectedMatches=3};SearchSamples=@(1..3|ForEach-Object {@{Milliseconds=100;PreviousGeneration=$_;CompletedGeneration=$_+1;ResultCount=3}});NativePreviewSamples=@(@{Milliseconds=100});MapPreviewSamples=@(@{Milliseconds=100});Model=@{Status='ok';TotalMs=100};Heartbeat=@{SampleCount=2;P95Ms=10;MaxMs=20}}
}
$warm=NavigationFixture 'warm'
foreach($budget in @('warm-search','native-preview','map-preview','first-model-availability','heartbeat-p95','heartbeat-maximum')){
    $cold=NavigationFixture 'cold'
    switch($budget){
        'warm-search' {$cold.SearchSamples[0].Milliseconds=501}
        'native-preview' {$cold.NativePreviewSamples[0].Milliseconds=251}
        'map-preview' {$cold.MapPreviewSamples[0].Milliseconds=251}
        'first-model-availability' {$cold.Model.TotalMs=180001}
        'heartbeat-p95' {$cold.Heartbeat.P95Ms=201}
        'heartbeat-maximum' {$cold.Heartbeat.MaxMs=1001}
    }
    $result=@(Get-NavigationBudgetChecks @($cold,$warm) $false)|Where-Object {$_.Budget -eq $budget}
    Check (!$result.Pass -and $result.Actual -gt $result.Limit) "cold-start worker slow $budget sample fails despite passing warm worker"
}
$good=@(Get-NavigationBudgetChecks @((NavigationFixture 'cold'),$warm) $false)
Check ($good.Count -eq 6 -and @($good|Where-Object {!$_.Pass}).Count -eq 0) 'all-worker navigation checks pass only when every measured budget passes'
$incomplete=NavigationFixture 'cold';$incomplete.NativePreviewSamples=@()
Check (!(@(Get-NavigationBudgetChecks @($incomplete,$warm) $false)|Where-Object {$_.Budget -eq 'native-preview'}).Pass) 'missing cold-worker navigation observations cannot pass using warm-worker observations'
$evidenceDirectory=Join-Path $root 'partial-samples';[void][IO.Directory]::CreateDirectory($evidenceDirectory)
foreach($phase in @('model-index','model-preview')){
    $partialPath=Join-Path $evidenceDirectory ($phase+'.json')
    $record=[ordered]@{Status='Running';SearchSamples=@(@{Milliseconds=501;Diagnostics=@{ProcessCpuMs=12;GCCollections=@(0,1,0)}});NativePreviewSamples=@(@{Milliseconds=251});MapPreviewSamples=@(@{Milliseconds=252});Model=@{IndexMs=123;ContextId='synthetic-context'}}
    $evidence=New-WorkerEvidence $partialPath $record
    Set-WorkerPhase $evidence $phase
    Reject {Invoke-ObservedOperation $evidence {throw "Injected $phase timeout"}} "$phase observed-operation helper persists failure before rethrowing"
    $saved=Get-Content $partialPath -Raw|ConvertFrom-Json
    Check ($saved.Status -eq 'Fail' -and $saved.Phase -eq $phase -and $saved.Error -match 'Injected' -and $saved.Model.IndexMs -eq 123 -and $saved.Model.Status -eq 'Fail' -and $saved.Model.FailurePhase -eq $phase -and $saved.Model.LastError -match 'Injected') "$phase failure preserves phase, error, model failure state and prior model observation"
    Check ($saved.SearchSamples[0].Milliseconds -eq 501 -and $saved.NativePreviewSamples[0].Milliseconds -eq 251 -and $saved.MapPreviewSamples[0].Milliseconds -eq 252 -and $saved.SearchSamples[0].Diagnostics.GCCollections[1] -eq 1) "$phase failure retains every earlier sample including slow maxima and its diagnostics"
    Check ($saved.ActivePhaseDiagnostics.GCCollections.Count -eq 3 -and $saved.Diagnostics.ProcessCpuMs -ge 0 -and $saved.ActivePhaseElapsedMs -ge 0) "$phase failure persists active-phase and worker CPU/GC diagnostics"
}
Check (@(Read-ObservedSamples $evidenceDirectory).Count -eq 2) 'failure aggregation reads failed worker evidence rather than only successful in-memory samples'
$wrapper=Join-Path $PSScriptRoot 'Measure-DqixNavigation.ps1'
Reject {& $wrapper -AppDirectory $root -CheckpointPath 'not-read' -CacheRoot 'not-written' -OutputRoot 'not-written' -WarmSamples 2} 'legacy wrapper rejects fewer than three warm samples before invoking worker'
Check ($source.Contains('Get-NavigationBudgetChecks $samples.ToArray()') -and $source.Contains('Fail-WorkerEvidence $evidence $failure')) 'production aggregation/failure path invokes the exercised all-worker and persistence helpers'
Write-Output "PASS: $script:checks ROM-free performance helper checks; no cohort performance measured. Evidence: $root"
