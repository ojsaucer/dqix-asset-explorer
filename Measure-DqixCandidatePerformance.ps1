<#
.SYNOPSIS
Candidate/cohort-aware performance measurement for the packaged DQIX viewer.
.DESCRIPTION
Runs one cold application-cache startup and three warm startup/navigation samples
from an extracted candidate bundle and an explicit prepared checkpoint. It measures
startup, time to visible window, first useful results, warm search, native/map
previews, first model availability, a UI heartbeat probe, peak working set and
application-cache bytes.

The harness does not prepare a ROM, copy game data, or write to the checkpoint.
Selections, startup caches and reports use the explicit cache/output roots. Model
measurement may read/write the existing derived model cache under the prepared
workspace (VIEWER_USER_DATA\model-cache); it is neither isolated nor cleared here.
A cold application cache does not imply a cold OS disk cache or cold model cache.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$AppDirectory,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$CacheRoot,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [string]$DataWorkspace,
    [ValidateSet('development','candidate')][string]$EvidenceLabel = 'development',
    [ValidateRange(3,10)][int]$WarmSamples = 3,
    [ValidateRange(30,1800)][int]$TimeoutSeconds = 300,
    [switch]$NavigationOnly,
    [switch]$Profile,
    [switch]$Worker,
    [ValidateSet('cold','warm')][string]$CacheState = 'warm',
    [string]$SamplePath,
    [int]$SampleIndex = 0
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'STA required.' }

$script:repo = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$script:timeout = $TimeoutSeconds

function Full-Path([string]$Path) { return [IO.Path]::GetFullPath($Path) }
function Hash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Write-Utf8Json([string]$Path, [object]$Value) {
    $directory = [IO.Path]::GetDirectoryName($Path)
    [void][IO.Directory]::CreateDirectory($directory)
    $json = $Value | ConvertTo-Json -Depth 20
    $pending=$Path+'.'+[guid]::NewGuid().ToString('N')+'.pending'
    [IO.File]::WriteAllText($pending, $json, (New-Object Text.UTF8Encoding($false)))
    if ([IO.File]::Exists($Path)) { [IO.File]::Replace($pending,$Path,[Management.Automation.Language.NullString]::Value) } else { [IO.File]::Move($pending,$Path) }
}
function Directory-Bytes([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Container)) { return [long]0 }
    [long]$total = 0
    foreach ($file in Get-ChildItem -LiteralPath $Path -Recurse -File -ErrorAction SilentlyContinue) {
        $total += $file.Length
    }
    return $total
}
function Percentile([double[]]$Values, [double]$Fraction) {
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $index = [int][Math]::Ceiling($Fraction * $sorted.Count) - 1
    if ($index -lt 0) { $index = 0 }
    return [double]$sorted[$index]
}
function Test-CacheSequence([long[]]$Values) {
    if ($Values.Count -lt 3) { return $false }
    for ($i=1;$i -lt $Values.Count;$i++) { if ($Values[$i] -gt $Values[$i-1]) { return $false } }
    return $true
}
function Pump-Ready([scriptblock]$Ready, [string]$Name, [int]$Seconds) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if (& $Ready) { return }
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw "Timed out waiting for $Name." }
        Start-Sleep -Milliseconds 10
    } while ($true)
}
function Assert-OutsideRepository([string]$Path, [string]$Label) {
    $full = Full-Path $Path
    if ($full.TrimEnd('\').Equals($script:repo, [StringComparison]::OrdinalIgnoreCase) -or
        $full.StartsWith($script:repo + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "$Label must be outside the repository checkout: $full"
    }
    return $full
}
function Find-SearchQuery([object]$Library) {
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($item in @($Library.Items | Select-Object -First 300)) {
        foreach ($field in @($item.Name, $item.SearchText)) {
            if ([string]::IsNullOrWhiteSpace([string]$field)) { continue }
            foreach ($match in [regex]::Matches([string]$field, '[A-Za-z0-9_]{5,24}')) {
                $token = $match.Value.ToLowerInvariant()
                if (!$seen.Add($token)) { continue }
                $count = $Library.Filter($token, '', '', '', $false, $false, $false).Count
                if ($count -ge 3 -and $count -le 200 -and $count -lt $Library.Items.Count) {
                    return [pscustomobject]@{ Query = $token; ExpectedMatches = $count }
                }
            }
        }
    }
    throw 'No representative cohort-derived query produced 3..200 matches and fewer than the baseline. Do not substitute a single-result query.'
}
function Diagnostics-Start {
    return [pscustomobject]@{ CPU = [Diagnostics.Process]::GetCurrentProcess().TotalProcessorTime.TotalMilliseconds; GC = @(0..2 | ForEach-Object { [GC]::CollectionCount($_) }) }
}
function Diagnostics-Delta($Before) {
    return [ordered]@{ ProcessCpuMs = [Math]::Round(([Diagnostics.Process]::GetCurrentProcess().TotalProcessorTime.TotalMilliseconds - $Before.CPU),3); GCCollections = @(0..2 | ForEach-Object { [GC]::CollectionCount($_) - $Before.GC[$_] }); Interpretation = 'CPU is process-wide; wall time also includes debounce, message pumping and scheduling. GC counts indicate collections, not pause durations.' }
}
function Assert-StartupCacheInput([string]$State,[long]$BytesBefore) {
    if ($State -eq 'cold' -and $BytesBefore -ne 0) { throw 'Cold worker requires an empty startup cache.' }
    if ($State -eq 'warm' -and $BytesBefore -eq 0) { throw 'Warm worker requires a populated startup cache.' }
    if ($State -notin @('cold','warm')) { throw 'Unknown requested cache state.' }
}
function Assert-StartupCacheState([string]$Requested,[string]$Actual) {
    if ($Actual -cne $Requested) { throw "Startup helper cache state differs: requested $Requested; actual $Actual." }
}
function New-WorkerEvidence([string]$Path,[object]$Record) {
    return [pscustomobject]@{Path=$Path;Record=$Record;Before=(Diagnostics-Start);PhaseBefore=(Diagnostics-Start);Clock=[Diagnostics.Stopwatch]::StartNew()}
}
function Save-WorkerEvidence($Evidence) {
    $Evidence.Record['ObservedAt']=[DateTime]::UtcNow.ToString('o')
    $Evidence.Record['ActivePhaseElapsedMs']=[Math]::Round($Evidence.Clock.Elapsed.TotalMilliseconds,3)
    $Evidence.Record['ActivePhaseDiagnostics']=Diagnostics-Delta $Evidence.PhaseBefore
    $Evidence.Record['Diagnostics']=Diagnostics-Delta $Evidence.Before
    Write-Utf8Json $Evidence.Path $Evidence.Record
}
function Set-WorkerPhase($Evidence,[string]$Phase,[object]$Observation=$null) {
    $Evidence.Record['Phase']=$Phase
    $Evidence.Record['ActiveObservation']=$Observation
    $Evidence.PhaseBefore=Diagnostics-Start
    $Evidence.Clock.Restart()
    Save-WorkerEvidence $Evidence
}
function Fail-WorkerEvidence($Evidence,[object]$ErrorRecord) {
    $Evidence.Record['Status']='Fail'
    $Evidence.Record['Error']=if($ErrorRecord -is [Management.Automation.ErrorRecord]){$ErrorRecord.Exception.ToString()}else{$ErrorRecord.ToString()}
    if ($Evidence.Record['Phase'] -like 'model-*' -and $null -ne $Evidence.Record['Model']) {
        $Evidence.Record['Model']['Status']='Fail'
        $Evidence.Record['Model']['LastError']=$Evidence.Record['Error']
        $Evidence.Record['Model']['FailurePhase']=$Evidence.Record['Phase']
    }
    Save-WorkerEvidence $Evidence
}
function Invoke-ObservedOperation($Evidence,[scriptblock]$Action) {
    try { & $Action } catch { Fail-WorkerEvidence $Evidence $_; throw }
}
function Wait-WorkerThumbnailShutdown($Viewer,$Evidence,[int]$DeadlineMilliseconds=10000) {
    if ($Viewer.WaitForThumbnailShutdown($DeadlineMilliseconds)) { return }
    $message='Shutdown incomplete: thumbnail/model workers exceeded the drain deadline. Worker retained asynchronously until cleanup finishes; no successful final sample is claimed.'
    try { Fail-WorkerEvidence $Evidence $message } catch { Write-Warning ("Could not persist incomplete-shutdown evidence: " + $_) }
    Write-Warning $message
    # A failed deadline is not permission to terminate a staging factory. Keep the
    # UI responsive and resources leased; the parent's existing forced-process timeout
    # remains a separate failure, not a successful or graceful shutdown.
    $drainTimer=[Windows.Forms.Timer]::new();$drainTimer.Interval=25
    $drainTimer.add_Tick({ if ($Viewer.ThumbnailWorkIsQuiescent) { [Windows.Forms.Application]::ExitThread() } })
    try {
        $drainTimer.Start()
        while (!$Viewer.ThumbnailWorkIsQuiescent) { [Windows.Forms.Application]::Run() }
    } finally { $drainTimer.Stop();$drainTimer.Dispose() }
    throw $message
}
function Read-ObservedSamples([string]$Directory) {
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Filter '*.json' -File) { Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json }
}
function Set-SearchAndWait($Viewer,$Search,[string]$Query,[int]$Count,[string]$Label,[bool]$Rendered=$false) {
    $generation = $Viewer.CompletedSearchGeneration
    $changed = $Search.Text -cne $Query
    $Search.Text = $Query
    Pump-Ready { (!$changed -or $Viewer.CompletedSearchGeneration -gt $generation) -and $Viewer.VisibleResultCount -eq $Count -and (!$Rendered -or $Viewer.PageReady) } $Label $script:timeout
}
function Assert-Nonoverlap([hashtable]$Roots) {
    $Roots['Repository']=$script:repo
    $names = @($Roots.Keys)
    foreach ($name in $names) {
        $probe=Full-Path $Roots[$name]
        while ($probe) {
            if (Test-Path -LiteralPath $probe) {
                if (((Get-Item -LiteralPath $probe -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Root $name traverses a reparse point: $probe" }
            }
            $probe=[IO.Path]::GetDirectoryName($probe)
        }
    }
    for ($i=0;$i -lt $names.Count;$i++) {
        for ($j=$i+1;$j -lt $names.Count;$j++) {
            $a=(Full-Path $Roots[$names[$i]]).TrimEnd('\')
            $b=(Full-Path $Roots[$names[$j]]).TrimEnd('\')
            if ($a.Equals($b,[StringComparison]::OrdinalIgnoreCase) -or $a.StartsWith($b+'\',[StringComparison]::OrdinalIgnoreCase) -or $b.StartsWith($a+'\',[StringComparison]::OrdinalIgnoreCase)) { throw "Roots overlap: $($names[$i]) and $($names[$j])." }
        }
    }
}
function Run-WorkerSample {
    $process = [Diagnostics.Process]::GetCurrentProcess()
    $processStart = $process.StartTime.ToUniversalTime()
    $app = Full-Path $AppDirectory
    $checkpoint = Full-Path $CheckpointPath
    $cache = Full-Path $CacheRoot
    $sampleFile = Full-Path $SamplePath
    $startedAt = [DateTime]::UtcNow
    $workerDiagnostics = Diagnostics-Start

    $checkpointObject = Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8 | ConvertFrom-Json
    $dataRoot = Full-Path ([string]$checkpointObject.DataWorkspace)
    if ($DataWorkspace) {
        $requested = Full-Path $DataWorkspace
        if (!$requested.Equals($dataRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Explicit DataWorkspace differs from the checkpoint: $requested"
        }
    }
    Assert-OutsideRepository $checkpoint 'CheckpointPath' | Out-Null
    Assert-Nonoverlap @{ App=$app; Data=$dataRoot; Cache=$cache; Output=(Full-Path $OutputRoot) }
    if (!$sampleFile.StartsWith((Full-Path $OutputRoot).TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Worker SamplePath must be inside OutputRoot.' }
    [void][IO.Directory]::CreateDirectory($cache)
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($sampleFile))
    $searchSamples = New-Object 'System.Collections.Generic.List[object]'
    $nativeSamples = New-Object 'System.Collections.Generic.List[object]'
    $mapSamples = New-Object 'System.Collections.Generic.List[object]'
    $model=[ordered]@{Status='Not tested (NavigationOnly)';IndexMs=$null;FirstPreviewMs=$null;TotalMs=$null;ContextId=$null;LastError=$null;Diagnostics=$null}
    $partialTimings=[ordered]@{}
    $evidence=New-WorkerEvidence $sampleFile ([ordered]@{
        SchemaVersion=1;Kind='dqix-candidate-performance-sample';Status='Running';Phase='cache-validation'
        CacheState=$CacheState;SampleIndex=$SampleIndex;StartedAt=$startedAt.ToString('o');AppDirectory=$app;Checkpoint=$checkpoint;DataWorkspace=$dataRoot
        SearchSamples=$searchSamples;NativePreviewSamples=$nativeSamples;MapPreviewSamples=$mapSamples;Timings=$partialTimings;Model=$model
    })
    $viewer=$null;$heartbeat=$null;$modelCacheDirectory=$null;$modelCacheBytesBefore=0
    try {
    Set-WorkerPhase $evidence 'cache-validation'
    $cacheBefore = Directory-Bytes (Join-Path $cache 'startup-cache')
    Assert-StartupCacheInput $CacheState $cacheBefore

    Set-WorkerPhase $evidence 'startup'
    $startupWatch = [Diagnostics.Stopwatch]::StartNew()
    $startup = & "$app\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpoint `
        -CacheDirectory (Join-Path $cache 'startup-cache') `
        -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) `
        -CancellationToken ([Threading.CancellationToken]::None)
    $startupWatch.Stop()
    $processToStartupReturn = ([DateTime]::UtcNow - $processStart).TotalMilliseconds
    $partialTimings['StartupHelperMs']=$startupWatch.Elapsed.TotalMilliseconds
    $partialTimings['ProcessToStartupReturnMs']=$processToStartupReturn
    if ($null -eq $startup -or $null -eq $startup.Library) { throw 'Startup helper returned no library.' }
    Assert-StartupCacheState $CacheState ([string]$startup.CacheState)
    $library = $startup.Library
    if (!$dataRoot.Equals((Full-Path ([string]$startup.DataWorkspace)), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Startup helper resolved a different prepared data workspace.'
    }
    $modelCacheDirectory = [string]$library.ModelOptions.CacheDirectory
    $modelCacheBytesBefore = Directory-Bytes $modelCacheDirectory
    [DqixViewerTrace]::Reset()

    Set-WorkerPhase $evidence 'viewer-construction'
    $viewerWatch = [Diagnostics.Stopwatch]::StartNew()
    $viewer = [DqixTextureViewer]::new($library, (Join-Path $cache ('selections-' + [guid]::NewGuid().ToString('N'))))
    $viewer.SuppressErrorDialogs = $true
    $viewer.AttachMaps($startup.Maps)
    $viewerWatch.Stop()

    $partialTimings['ViewerConstructionMs']=$viewerWatch.Elapsed.TotalMilliseconds
    Set-WorkerPhase $evidence 'first-useful-results'
    $showWatch = [Diagnostics.Stopwatch]::StartNew()
    $viewer.Show()
    [Windows.Forms.Application]::DoEvents()
    $showWatch.Stop()
    $timeToVisibleWindow = ([DateTime]::UtcNow - $processStart).TotalMilliseconds
    Pump-Ready { $viewer.PageReady -and $viewer.InspectorReady } 'first useful results' $script:timeout
    $firstUsefulResults = ([DateTime]::UtcNow - $processStart).TotalMilliseconds
    $partialTimings['TimeToVisibleWindowMs']=$timeToVisibleWindow
    $partialTimings['FirstUsefulResultsMs']=$firstUsefulResults
    Set-WorkerPhase $evidence 'search-warm-up'

    $search = $viewer.Controls.Find('Search', $true)[0]
    $grid = $viewer.Controls.Find('Textures', $true)[0]
    $search.Text = ''
    Pump-Ready { $viewer.VisibleResultCount -ge 1 -and $viewer.PageReady } 'texture baseline' $script:timeout
    $baseCount = $viewer.VisibleResultCount
    $query = Find-SearchQuery $library
    $evidence.Record['Catalog']=[ordered]@{SearchQuery=$query.Query;SearchExpectedMatches=$query.ExpectedMatches;BaseVisibleTextures=$baseCount;CacheState=[string]$startup.CacheState}

    # Warm the query path and leave a fully rendered baseline before starting the
    # measured samples. A reset that returns only a count can still have thumbnail
    # work queued from the previous result set, which would contaminate the next
    # search timing.
    Set-SearchAndWait $viewer $search $query.Query $query.ExpectedMatches 'warm search warm-up'
    Set-SearchAndWait $viewer $search '' $baseCount 'texture baseline after warm-up' $true

    $script:hbTicks = New-Object 'System.Collections.Generic.List[double]'
    $evidence.Record['HeartbeatDelaySamplesMs']=$script:hbTicks
    $script:hbLast = [Diagnostics.Stopwatch]::GetTimestamp()
    $heartbeat = New-Object Windows.Forms.Timer
    $heartbeat.Interval = 50
    $heartbeat.Add_Tick({
        $now = [Diagnostics.Stopwatch]::GetTimestamp()
        $elapsed = ($now - $script:hbLast) * 1000.0 / [Diagnostics.Stopwatch]::Frequency
        $script:hbLast = $now
        if ($elapsed -ge 0) { $script:hbTicks.Add([Math]::Max(0.0, $elapsed - 50.0)) }
    })
    $heartbeat.Start()
    # Prime the timer event handler (including its first PowerShell/JIT cost) before
    # any measured operation; otherwise the first tick can masquerade as search or
    # heartbeat latency in one arbitrary sample.
    $heartbeatPrime = [Diagnostics.Stopwatch]::StartNew()
    while ($heartbeatPrime.Elapsed.TotalMilliseconds -lt 500) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    $script:hbTicks.Clear()
    $script:hbLast = [Diagnostics.Stopwatch]::GetTimestamp()

    for ($i = 1; $i -le 3; $i++) {
        Set-WorkerPhase $evidence "search-reset-$i"
        Set-SearchAndWait $viewer $search '' $baseCount 'texture search reset' $true
        if ($Profile) { [DqixViewerTrace]::Reset() }
        Set-WorkerPhase $evidence "search-$i" ([ordered]@{Query=$query.Query;ExpectedMatches=$query.ExpectedMatches;PreviousGeneration=$viewer.CompletedSearchGeneration})
        $before = Diagnostics-Start
        $generation = $viewer.CompletedSearchGeneration
        $watch = [Diagnostics.Stopwatch]::StartNew()
        Set-SearchAndWait $viewer $search $query.Query $query.ExpectedMatches 'warm search results'
        $watch.Stop()
        $record = [ordered]@{
            Sample = $i
            Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
            ResultCount = $viewer.VisibleResultCount
            PreviousGeneration = $generation
            CompletedGeneration = $viewer.CompletedSearchGeneration
            Metric = 'Debounce-inclusive input-to-completed-result-set latency; thumbnail completion excluded.'
            Diagnostics = Diagnostics-Delta $before
        }
        if ($Profile) {
            $record.TraceTop = @([DqixViewerTrace]::Snapshot() | Where-Object { $_.Kind -eq 'work' } |
                Group-Object Phase | ForEach-Object {
                    [ordered]@{
                        Phase = $_.Name
                        Count = $_.Count
                        TotalMs = [Math]::Round((($_.Group | Measure-Object Milliseconds -Sum).Sum), 3)
                        MaxMs = [Math]::Round((($_.Group | Measure-Object Milliseconds -Maximum).Maximum), 3)
                    }
                } | Sort-Object TotalMs -Descending | Select-Object -First 8)
        }
        $searchSamples.Add($record)
        Save-WorkerEvidence $evidence
    }
    Set-SearchAndWait $viewer $search '' $baseCount 'texture baseline reset' $true

    $nativeAssets = @($library.Filter($query.Query, '', '', '', $false, $false, $false) | Select-Object -First 3)
    if ($nativeAssets.Count -eq 0) { $nativeAssets = @($library.Items | Select-Object -First 3) }
    if ($nativeAssets.Count -eq 0) { throw 'Cohort has no native texture assets.' }
    for ($i = 0; $i -lt 3; $i++) {
        $asset = $nativeAssets[$i % $nativeAssets.Count]
        Set-WorkerPhase $evidence ('native-preview-'+($i+1)) ([ordered]@{AssetId=$asset.Id})
        $before = Diagnostics-Start
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $viewer.Inspect($asset)
        Pump-Ready { $viewer.InspectedAssetId -eq $asset.Id -and $viewer.InspectorReady } 'native texture preview' $script:timeout
        $watch.Stop()
        $nativeSamples.Add([ordered]@{
            Sample = $i + 1
            Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
            AssetId = $asset.Id
            Diagnostics = Diagnostics-Delta $before
        })
        Save-WorkerEvidence $evidence
    }

    $mapRows = @($startup.Maps)
    if ($mapRows.Count -eq 0) { throw 'Cohort has no map sources.' }
    $mapIdentities = @($mapRows | ForEach-Object { [DqixViewerLibrary]::Field($_, 'Source') } |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique -First 3)
    if ($mapIdentities.Count -eq 0) { throw 'Cohort map rows have no source identities.' }
    $tabs = $viewer.Controls.Find('InspectorTabs', $true)[0]
    $tabs.SelectedTab = $tabs.TabPages['MapTab']
    [Windows.Forms.Application]::DoEvents()
    for ($i = 0; $i -lt $mapIdentities.Count; $i++) {
        $identity = $mapIdentities[$i]
        Set-WorkerPhase $evidence ('map-preview-'+($i+1)) ([ordered]@{Source=$identity})
        $before = Diagnostics-Start
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $viewer.MapBrowser.SelectSource($identity)
        Pump-Ready { $viewer.MapBrowser.CurrentSource -eq $identity -and $viewer.MapBrowser.PreviewReady } 'map preview' $script:timeout
        $watch.Stop()
        $mapSamples.Add([ordered]@{
            Sample = $i + 1
            Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
            Source = $identity
            Diagnostics = Diagnostics-Delta $before
        })
        Save-WorkerEvidence $evidence
    }
    $idleHeartbeat = [Diagnostics.Stopwatch]::StartNew()
    while ($idleHeartbeat.Elapsed.TotalMilliseconds -lt 1200) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    $heartbeat.Stop()
    $heartbeatValues = [double[]]@($script:hbTicks)
    $heartbeatP95 = Percentile $heartbeatValues 0.95
    $heartbeatMax = if ($heartbeatValues.Count -gt 0) { ($heartbeatValues | Measure-Object -Maximum).Maximum } else { $null }
    $trace = @([DqixViewerTrace]::Snapshot() | Where-Object { $_.Kind -eq 'queue-wait' })
    $traceValues = [double[]]@($trace | ForEach-Object { $_.Milliseconds })
    $traceP95 = Percentile $traceValues 0.95
    $traceMax = if ($traceValues.Count -gt 0) { ($traceValues | Measure-Object -Maximum).Maximum } else { $null }
    $evidence.Record['Heartbeat']=[ordered]@{SampleCount=$heartbeatValues.Count;P95Ms=$heartbeatP95;MaxMs=$heartbeatMax;TraceQueueSampleCount=$traceValues.Count;TraceQueueP95Ms=$traceP95;TraceQueueMaxMs=$traceMax}

    if (!$NavigationOnly) {
        $model.Status='Running'
        Set-WorkerPhase $evidence 'model-index'
        $before = Diagnostics-Start
        $modelWatch = [Diagnostics.Stopwatch]::StartNew()
        $viewer.OpenModels()
        $viewer.ModelBrowser.UseSelectedTextureOnly($false)
        Invoke-ObservedOperation $evidence { Pump-Ready { $null -ne $viewer.ModelBrowser -and (($viewer.ModelBrowser.IndexReady -and !$viewer.ModelBrowser.IsBusy) -or $viewer.ModelBrowser.LastError) } 'model index' $script:timeout }
        if (!$viewer.ModelBrowser.IndexReady) { throw ("Model index unavailable: " + $viewer.ModelBrowser.LastError) }
        $indexMs = $modelWatch.Elapsed.TotalMilliseconds
        $model.IndexMs=$indexMs
        $model.Diagnostics=Diagnostics-Delta $before
        $contexts = @($viewer.ModelBrowser.Index.Contexts | Where-Object { $_.AssetIds.Count -gt 0 })
        if ($contexts.Count -eq 0) { throw 'Cohort has no admitted model context.' }
        $context = $contexts[0]
        $model.ContextId=$context.Id
        Set-WorkerPhase $evidence 'model-preview' ([ordered]@{ContextId=$context.Id})
        $previewWatch = [Diagnostics.Stopwatch]::StartNew()
        $viewer.ModelBrowser.SelectContext($context.Id)
        $viewer.ModelBrowser.StartPreview($false)
        Invoke-ObservedOperation $evidence { Pump-Ready { !$viewer.ModelBrowser.IsBusy } 'first model preview' $script:timeout }
        $previewWatch.Stop()
        if ($null -eq $viewer.ModelBrowser.CurrentResult) {
            throw ("First model preview produced no result: " + $viewer.ModelBrowser.LastError)
        }
        $model = [ordered]@{
            Status = 'ok'
            IndexMs = [Math]::Round($indexMs, 3)
            FirstPreviewMs = [Math]::Round($previewWatch.Elapsed.TotalMilliseconds, 3)
            TotalMs = [Math]::Round($indexMs + $previewWatch.Elapsed.TotalMilliseconds, 3)
            ContextId = $context.Id
            LastError = $viewer.ModelBrowser.LastError
            Diagnostics = Diagnostics-Delta $before
        }
        $evidence.Record['Model']=$model
        Save-WorkerEvidence $evidence
    }

    Set-WorkerPhase $evidence 'sample-finalization'
    $peak = $process.PeakWorkingSet64
    $workingSet = $process.WorkingSet64
    # Keep measured navigation/memory intervals unchanged. Final cache bytes, however,
    # must follow factory finally/cleanup, not merely the index/preview worker count.
    Set-WorkerPhase $evidence 'shutdown-quiescence'
    Wait-WorkerThumbnailShutdown $viewer $evidence
    $viewer.Dispose()
    $viewer = $null
    $cacheBytes = Directory-Bytes $cache
    $startupCacheBytes = Directory-Bytes (Join-Path $cache 'startup-cache')
    $checkpointHashValue = Hash $checkpoint
    $searchArray = $searchSamples.ToArray()
    $nativeArray = $nativeSamples.ToArray()
    $mapArray = $mapSamples.ToArray()
    $sample = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-candidate-performance-sample'
        EvidenceLabel = $EvidenceLabel
        HumanReviewPerformed = $false
        CacheState = $CacheState
        CacheCondition = 'Application cache only; operating-system disk cache is not controlled.'
        SampleIndex = $SampleIndex
        NavigationOnly = [bool]$NavigationOnly
        Profile = [bool]$Profile
        StartedAt = $startedAt.ToString('o')
        FinishedAt = [DateTime]::UtcNow.ToString('o')
        AppDirectory = $app
        Checkpoint = $checkpoint
        CheckpointSHA256 = $checkpointHashValue
        DataWorkspace = $dataRoot
        RomSHA256 = [string]$checkpointObject.RomSHA256
        Environment = [ordered]@{
            PowerShell = $PSVersionTable.PSVersion.ToString()
            CLR = [Environment]::Version.ToString()
            OS = [Environment]::OSVersion.VersionString
            Apartment = [Threading.Thread]::CurrentThread.ApartmentState.ToString()
            ProcessorCount = [Environment]::ProcessorCount
            WorkingSetLimitBytes = 1073741824
        }
        Catalog = [ordered]@{
            Assets = $library.Items.Count
            Occurrences = $library.OccurrenceCount
            Sprites = $library.Sprites.Count
            Maps = $mapRows.Count
            BaseVisibleTextures = $baseCount
            SearchQuery = $query.Query
            SearchExpectedMatches = $query.ExpectedMatches
            CacheState = [string]$startup.CacheState
        }
        Timings = [ordered]@{
            ProcessToStartupReturnMs = [Math]::Round($processToStartupReturn, 3)
            StartupHelperMs = [Math]::Round($startupWatch.Elapsed.TotalMilliseconds, 3)
            ViewerConstructionMs = [Math]::Round($viewerWatch.Elapsed.TotalMilliseconds, 3)
            TimeToVisibleWindowMs = [Math]::Round($timeToVisibleWindow, 3)
            ShowMs = [Math]::Round($showWatch.Elapsed.TotalMilliseconds, 3)
            FirstUsefulResultsMs = [Math]::Round($firstUsefulResults, 3)
        }
        SearchSamples = $searchArray
        NativePreviewSamples = $nativeArray
        MapPreviewSamples = $mapArray
        Model = $model
        Heartbeat = [ordered]@{
            Probe = '50 ms WinForms timer delay observed while the UI message loop was pumped during warm search/native/map work.'
            SampleCount = $heartbeatValues.Count
            P95Ms = if ($null -eq $heartbeatP95) { $null } else { [Math]::Round($heartbeatP95, 3) }
            MaxMs = if ($null -eq $heartbeatMax) { $null } else { [Math]::Round($heartbeatMax, 3) }
            TraceQueueSampleCount = $traceValues.Count
            TraceQueueP95Ms = if ($null -eq $traceP95) { $null } else { [Math]::Round($traceP95, 3) }
            TraceQueueMaxMs = if ($null -eq $traceMax) { $null } else { [Math]::Round($traceMax, 3) }
            TraceDropped = [DqixViewerTrace]::Dropped
        }
        WorkingSet = [ordered]@{
            PeakBytes = $peak
            EndBytes = $workingSet
        }
        Cache = [ordered]@{
            StartupCacheDirectory = Join-Path $cache 'startup-cache'
            StartupCacheBytes = $startupCacheBytes
            TotalApplicationCacheBytes = $cacheBytes
            ModelCacheDirectory = $modelCacheDirectory
            ModelCacheBytesBefore = $modelCacheBytesBefore
            ModelCacheBytesAfter = Directory-Bytes $modelCacheDirectory
            ModelCacheCondition = 'Model measurement may write the existing derived cache under the prepared workspace; not isolated or cleared by this harness.'
        }
        CacheBytes = $startupCacheBytes
        Status = 'ok'
        Diagnostics = Diagnostics-Delta $workerDiagnostics
    }
    Write-Utf8Json $sampleFile $sample
    Write-Host ("SAMPLE {0} {1}: firstUseful={2:N0} ms searchMax={3:N0} ms nativeMax={4:N0} ms mapMax={5:N0} ms model={6}" -f `
        $CacheState, $SampleIndex, $firstUsefulResults,
        (($searchSamples | ForEach-Object { $_.Milliseconds } | Measure-Object -Maximum).Maximum),
        (($nativeSamples | ForEach-Object { $_.Milliseconds } | Measure-Object -Maximum).Maximum),
        (($mapSamples | ForEach-Object { $_.Milliseconds } | Measure-Object -Maximum).Maximum),
        $model.Status)
    return
    } catch {
        $failure=$_
        if ($null -ne $viewer -and $null -ne $viewer.ModelBrowser) { $model.LastError=$viewer.ModelBrowser.LastError }
        if ($null -ne $viewer) { $evidence.Record['ViewerAtFailure']=[ordered]@{CompletedSearchGeneration=$viewer.CompletedSearchGeneration;VisibleResultCount=$viewer.VisibleResultCount;PageReady=$viewer.PageReady;InspectorReady=$viewer.InspectorReady} }
        $evidence.Record['WorkingSet']=[ordered]@{PeakBytes=$process.PeakWorkingSet64;EndBytes=$process.WorkingSet64}
        $evidence.Record['Cache']=[ordered]@{TotalApplicationCacheBytes=(Directory-Bytes $cache);ModelCacheDirectory=$modelCacheDirectory;ModelCacheBytesBefore=$modelCacheBytesBefore;ModelCacheBytesAfter=$(if($modelCacheDirectory){Directory-Bytes $modelCacheDirectory}else{$null});ModelCacheCondition='Model measurement may write the existing derived cache under the prepared workspace; not isolated or cleared.'}
        Fail-WorkerEvidence $evidence $failure
        throw
    } finally {
        if ($null -ne $heartbeat) { $heartbeat.Stop();$heartbeat.Dispose() }
        if ($null -ne $viewer) {
            try { Wait-WorkerThumbnailShutdown $viewer $evidence }
            finally { if ($viewer.ThumbnailWorkIsQuiescent) { $viewer.Dispose() } }
        }
    }
}

if ($Worker) {
    Assert-OutsideRepository $AppDirectory 'AppDirectory' | Out-Null
    if ([string]::IsNullOrWhiteSpace($SamplePath)) { throw 'Worker requires -SamplePath.' }
    Run-WorkerSample
    exit 0
}

# Parent process: validate, launch isolated samples, aggregate.
$app = Assert-OutsideRepository $AppDirectory 'AppDirectory'
$checkpoint = Assert-OutsideRepository $CheckpointPath 'CheckpointPath'
$cache = Full-Path $CacheRoot
$output = Full-Path $OutputRoot
Assert-OutsideRepository $cache 'CacheRoot' | Out-Null
Assert-OutsideRepository $output 'OutputRoot' | Out-Null
if (!(Test-Path -LiteralPath $app -PathType Container)) { throw "App directory is missing: $app" }
if (!(Test-Path -LiteralPath $checkpoint -PathType Leaf)) { throw "Checkpoint is missing: $checkpoint" }
if (!(Test-Path -LiteralPath (Join-Path $app 'release-manifest.json') -PathType Leaf)) { throw 'App directory is not an extracted release bundle.' }
$checkpointObject = Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8 | ConvertFrom-Json
$dataRoot = Full-Path ([string]$checkpointObject.DataWorkspace)
Assert-Nonoverlap @{ App=$app; Data=$dataRoot; Cache=$cache; Output=$output }
foreach ($mutable in @($cache,$output)) {
    if ($checkpoint.Equals($mutable,[StringComparison]::OrdinalIgnoreCase) -or $checkpoint.StartsWith($mutable.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Checkpoint must not be inside a mutable cache/output root.' }
}
if (Test-Path -LiteralPath $cache) {
    if (@(Get-ChildItem -LiteralPath $cache -Force).Count -ne 0) { throw "CacheRoot must be fresh for the cold sample: $cache" }
} else {
    [void][IO.Directory]::CreateDirectory($cache)
}
if (Test-Path -LiteralPath $output) { throw "OutputRoot must be fresh: $output" }
[void][IO.Directory]::CreateDirectory($output)
[void][IO.Directory]::CreateDirectory((Join-Path $output 'samples'))
[void][IO.Directory]::CreateDirectory((Join-Path $output 'logs'))

if ($DataWorkspace) {
    $requested = Full-Path $DataWorkspace
    if (!$requested.Equals($dataRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Explicit DataWorkspace differs from the checkpoint: $requested"
    }
}
$packageFiles = [ordered]@{}
foreach ($name in @('release-manifest.json','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixAllFilesBrowser.cs','DqixExportRules.cs','DqixResearchPanel.cs','DqixViewerStartup.cs','Initialize-DqixViewerStartup.ps1','Start-DqixTextureViewer.ps1')) {
    $packageFiles[$name] = Hash (Join-Path $app $name)
}
$run = [ordered]@{
    SchemaVersion = 1
    Kind = 'dqix-candidate-performance'
    EvidenceLabel = $EvidenceLabel
    HumanReviewPerformed = $false
    StartedAt = [DateTime]::UtcNow.ToString('o')
    Harness = $PSCommandPath
    AppDirectory = $app
    Checkpoint = $checkpoint
    CheckpointSHA256 = Hash $checkpoint
    DataWorkspace = $dataRoot
    RomSHA256 = [string]$checkpointObject.RomSHA256
    CacheRoot = $cache
    OutputRoot = $output
    ModelCacheWriteScope = 'Model measurement may write the existing derived model cache under DataWorkspace\VIEWER_USER_DATA\model-cache, outside CacheRoot/OutputRoot. It is not isolated or cleared.'
    NavigationOnly = [bool]$NavigationOnly
    Profile = [bool]$Profile
    WarmSamplesRequested = $WarmSamples
    Environment = [ordered]@{
        PowerShell = $PSVersionTable.PSVersion.ToString()
        CLR = [Environment]::Version.ToString()
        OS = [Environment]::OSVersion.VersionString
        Apartment = [Threading.Thread]::CurrentThread.ApartmentState.ToString()
        ProcessorCount = [Environment]::ProcessorCount
        FreeSpaceBytes = (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($output))).AvailableFreeSpace
    }
    PackageFiles = $packageFiles
    Budgets = [ordered]@{
        ColdFirstUsefulMs = 60000
        WarmFirstUsefulMs = 30000
        WarmSearchMs = 500
        NativePreviewMs = 250
        MapPreviewMs = 250
        FirstModelAvailabilityMs = 180000
        WarmPeakWorkingSetBytes = 1073741824
        HeartbeatP95Ms = 200
        HeartbeatMaxMs = 1000
        CacheNoMonotonicGrowth = 'three identical warm cycles must not strictly increase cache bytes'
    }
}

$oldProfile = $env:DQIX_VIEWER_PROFILE
if ($Profile) { $env:DQIX_VIEWER_PROFILE = '1' } else { $env:DQIX_VIEWER_PROFILE = $null }
$samples = New-Object 'System.Collections.Generic.List[object]'
function Invoke-Sample([string]$State, [int]$Index) {
    $label = if ($Index -eq 0) { $State } else { "$State-$Index" }
    $sampleFile = Join-Path $output ("samples\$label.json")
    $logFile = Join-Path $output ("logs\$label.log")
    $arguments = @(
        '-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',"`"$PSCommandPath`"",
        '-Worker','-AppDirectory',"`"$app`"",'-CheckpointPath',"`"$checkpoint`"",
        '-CacheRoot',"`"$cache`"",'-OutputRoot',"`"$output`"",'-DataWorkspace',"`"$dataRoot`"",
        '-EvidenceLabel',$EvidenceLabel,'-WarmSamples',[string]$WarmSamples,'-TimeoutSeconds',[string]$TimeoutSeconds,
        '-CacheState',$State,'-SampleIndex',[string]$Index,'-SamplePath',"`"$sampleFile`""
    )
    if ($NavigationOnly) { $arguments += '-NavigationOnly' }
    if ($Profile) { $arguments += '-Profile' }
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $psi.Arguments = $arguments -join ' '
    $psi.WorkingDirectory = $script:repo
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($psi)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $limit = ($TimeoutSeconds + 600) * 1000
    if (!$process.WaitForExit($limit)) {
        try { $process.Kill() } catch { }
        [void]$process.WaitForExit(10000)
        $outText = if ($stdout.IsCompleted) { $stdout.Result } else { '[stdout drain incomplete]' }
        $errText = if ($stderr.IsCompleted) { $stderr.Result } else { '[stderr drain incomplete]' }
        [IO.File]::WriteAllText($logFile, "TIMEOUT after $limit ms`r`nSTDOUT`r`n$outText`r`nSTDERR`r`n$errText", (New-Object Text.UTF8Encoding($false)))
        if (Test-Path -LiteralPath $sampleFile -PathType Leaf) {
            $partial=Get-Content -LiteralPath $sampleFile -Raw -Encoding UTF8 | ConvertFrom-Json
            $partial.Status='Fail'
            $timeoutMessage="Outer worker timeout after $limit ms; last persisted phase/diagnostics retained."
            $partial | Add-Member NoteProperty Error $timeoutMessage -Force
            # Match Fail-WorkerEvidence: a timeout during a model phase must
            # leave an explicit model failure, not a stale ok/partial model row.
            if ([string]$partial.Phase -like 'model-*' -and $partial.PSObject.Properties['Model'] -and $null -ne $partial.Model) {
                $partial.Model | Add-Member NoteProperty Status 'Fail' -Force
                $partial.Model | Add-Member NoteProperty LastError $timeoutMessage -Force
                $partial.Model | Add-Member NoteProperty FailurePhase ([string]$partial.Phase) -Force
            }
            Write-Utf8Json $sampleFile $partial
        }
        throw "Performance sample $label timed out after $limit ms. Log: $logFile"
    }
    $outText = $stdout.Result
    $errText = $stderr.Result
    [IO.File]::WriteAllText($logFile, "STDOUT`r`n$outText`r`nSTDERR`r`n$errText", (New-Object Text.UTF8Encoding($false)))
    if ($process.ExitCode -ne 0) {
        throw "Performance sample $label failed with exit code $($process.ExitCode). Log: $logFile`r`n$errText"
    }
    if (!(Test-Path -LiteralPath $sampleFile -PathType Leaf)) { throw "Performance sample $label produced no JSON. Log: $logFile" }
    $sample = Get-Content -LiteralPath $sampleFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $sample | Add-Member -NotePropertyName CacheBytesAfter -NotePropertyValue ([long]$sample.Cache.StartupCacheBytes) -Force
    Write-Utf8Json $sampleFile $sample
    return $sample
}

try {
    $cold = Invoke-Sample 'cold' 0
    $samples.Add($cold)
    for ($i = 1; $i -le $WarmSamples; $i++) {
        $samples.Add((Invoke-Sample 'warm' $i))
    }
} catch {
    $run['Status']='Fail'
    $run['FinishedAt']=[DateTime]::UtcNow.ToString('o')
    $run['Error']=$_.Exception.ToString()
    $run['Samples']=@(Read-ObservedSamples (Join-Path $output 'samples'))
    Write-Utf8Json (Join-Path $output 'performance.json') $run
    throw
} finally {
    if ($null -eq $oldProfile) { Remove-Item Env:DQIX_VIEWER_PROFILE -ErrorAction SilentlyContinue } else { $env:DQIX_VIEWER_PROFILE = $oldProfile }
}

$warms = @($samples | Where-Object { $_.CacheState -eq 'warm' })
if ($warms.Count -ne $WarmSamples) { throw "Expected $WarmSamples warm samples, got $($warms.Count)." }
$checks = New-Object 'System.Collections.Generic.List[object]'
function Add-Check([string]$Name, [object]$Actual, [object]$Limit, [string]$Unit, [bool]$Pass, [string]$Detail) {
    $checks.Add([pscustomobject]@{ Budget = $Name; Actual = $Actual; Limit = $Limit; Unit = $Unit; Pass = $Pass; Detail = $Detail })
}
function Value-At([object]$Item, [string]$Path) {
    $value = $Item
    foreach ($part in $Path.Split('.')) { $value = $value.$part }
    return $value
}
function Max-Property([object[]]$Items, [string]$Property) {
    $values = @($Items | ForEach-Object { [double](Value-At $_ $Property) })
    if ($values.Count -eq 0) { return $null }
    return ($values | Measure-Object -Maximum).Maximum
}
function Max-SampleMilliseconds([object[]]$Items, [string]$Property) {
    $values = @($Items | ForEach-Object { Value-At $_ $Property } | ForEach-Object { [double]$_.Milliseconds })
    if ($values.Count -eq 0) { return $null }
    return ($values | Measure-Object -Maximum).Maximum
}
function Get-NavigationBudgetChecks([object[]]$Items,[bool]$NavigationOnly) {
    $specs=@(
        @('warm-search','SearchSamples',500,'samples'),
        @('native-preview','NativePreviewSamples',250,'samples'),
        @('map-preview','MapPreviewSamples',250,'samples'),
        @('heartbeat-p95','Heartbeat.P95Ms',200,'property'),
        @('heartbeat-maximum','Heartbeat.MaxMs',1000,'property')
    )
    if (!$NavigationOnly) { $specs+=,@('first-model-availability','Model.TotalMs',180000,'property') }
    foreach ($spec in $specs) {
        $valid=$Items.Count -gt 0
        if ($spec[3] -eq 'samples') {
            $maximum=Max-SampleMilliseconds $Items $spec[1]
            foreach ($item in $Items) {
                $observations=@(Value-At $item $spec[1])
                if ($observations.Count -lt 1) { $valid=$false }
                foreach ($observation in $observations) { if ($null -eq $observation.Milliseconds -or [double]$observation.Milliseconds -lt 0) { $valid=$false } }
            }
        } else {
            $maximum=Max-Property $Items $spec[1]
            foreach ($item in $Items) { $value=Value-At $item $spec[1];if ($null -eq $value -or [double]$value -lt 0) { $valid=$false } }
        }
        if ($spec[0] -eq 'warm-search') {
            foreach ($item in $Items) {
                if (@($item.SearchSamples).Count -ne 3 -or $item.Catalog.SearchExpectedMatches -lt 3) { $valid=$false }
                foreach ($sample in $item.SearchSamples) { if ($sample.CompletedGeneration -le $sample.PreviousGeneration -or $sample.ResultCount -ne $item.Catalog.SearchExpectedMatches) { $valid=$false } }
            }
        }
        if ($spec[0] -like 'heartbeat-*' -and @($Items|Where-Object {$_.Heartbeat.SampleCount -lt 1}).Count -gt 0) { $valid=$false }
        if ($spec[0] -eq 'first-model-availability' -and @($Items|Where-Object {$_.Model.Status -ne 'ok'}).Count -gt 0) { $valid=$false }
        [pscustomobject]@{Budget=$spec[0];Actual=$maximum;Limit=$spec[2];Unit='ms';Pass=($valid -and $null -ne $maximum -and $maximum -le $spec[2]);Detail='Maximum across ALL measured workers, including navigation after warm-up in the cold-start worker. Search includes debounce; no outliers discarded.'}
    }
}

$coldFirst = [double]$cold.Timings.FirstUsefulResultsMs
Add-Check 'cold-first-useful-results' ([Math]::Round($coldFirst, 1)) 60000 'ms' ($coldFirst -le 60000) 'One cold application-cache worker; OS disk cache not controlled.'

$warmFirst = [double](Max-Property $warms 'Timings.FirstUsefulResultsMs')
Add-Check 'warm-first-useful-results' ([Math]::Round($warmFirst, 1)) 30000 'ms' ($warmFirst -le 30000) 'Maximum of three warm samples.'

$navigationChecks=@(Get-NavigationBudgetChecks $samples.ToArray() ([bool]$NavigationOnly))
foreach ($check in $navigationChecks) { Add-Check $check.Budget $check.Actual $check.Limit $check.Unit $check.Pass $check.Detail }
$searchMax=($navigationChecks|Where-Object {$_.Budget -eq 'warm-search'}).Actual
$nativeMax=($navigationChecks|Where-Object {$_.Budget -eq 'native-preview'}).Actual
$mapMax=($navigationChecks|Where-Object {$_.Budget -eq 'map-preview'}).Actual
$heartbeatP95=($navigationChecks|Where-Object {$_.Budget -eq 'heartbeat-p95'}).Actual
$heartbeatMaximum=($navigationChecks|Where-Object {$_.Budget -eq 'heartbeat-maximum'}).Actual
$modelMax=$null
if (!$NavigationOnly) { $modelMax=($navigationChecks|Where-Object {$_.Budget -eq 'first-model-availability'}).Actual }
else {
    Add-Check 'first-model-availability' 'not sampled' 180000 'ms' $true 'NavigationOnly run; model measurement intentionally skipped.'
}

$peakMax = [double](Max-Property $warms 'WorkingSet.PeakBytes')
Add-Check 'warm-peak-working-set' ([Math]::Round($peakMax / 1MB, 1)) 1024 'MiB' ($peakMax -le 1073741824) 'Maximum warm process peak working set.'

$cacheSequence = @($warms | ForEach-Object { [long]$_.Cache.StartupCacheBytes })
Add-Check 'warm-cache-no-monotonic-growth' ($cacheSequence -join ' -> ') 'no strict increase across three warm cycles' 'bytes' (Test-CacheSequence $cacheSequence) 'Every adjacent pair checked for any growth; at least three warm samples required. Startup application-cache bytes only; per-worker selection directories and the prepared-workspace model cache are excluded and reported separately.'

Add-Check 'sample-count' $samples.Count ($WarmSamples + 1) 'workers' ($samples.Count -eq ($WarmSamples + 1)) 'One cold plus requested warm samples.'
$failed = @($checks | Where-Object { !$_.Pass })
$status = if ($failed.Count -eq 0) { 'Pass' } else { 'Fail' }
$run['FinishedAt'] = [DateTime]::UtcNow.ToString('o')
$run['Samples'] = $samples.ToArray()
$run['Aggregate'] = [ordered]@{
    NavigationBudgetScope = 'ALL measured workers, including navigation after warm-up in the cold-start worker; legacy WarmSearch/WarmHeartbeat field names describe warmed navigation, not a warm-worker-only filter.'
    ColdFirstUsefulMs = [Math]::Round($coldFirst, 1)
    WarmFirstUsefulMaxMs = [Math]::Round($warmFirst, 1)
    WarmSearchMaxMs = [Math]::Round([double]$searchMax, 1)
    NativePreviewMaxMs = [Math]::Round([double]$nativeMax, 1)
    MapPreviewMaxMs = [Math]::Round([double]$mapMax, 1)
    FirstModelAvailabilityMaxMs = if ($null -eq $modelMax) { $null } else { [Math]::Round($modelMax, 1) }
    WarmPeakWorkingSetBytes = $peakMax
    WarmHeartbeatP95Ms = [Math]::Round($heartbeatP95, 1)
    WarmHeartbeatMaxMs = [Math]::Round($heartbeatMaximum, 1)
    WarmCacheBytes = $cacheSequence
}
$run['Checks'] = $checks.ToArray()
$run['Status'] = $status
$run['FailedChecks'] = @($failed | ForEach-Object { $_.Budget })
$run['Limitations'] = @(
    'Cold means a fresh application cache, not a cold OS disk cache.',
    'Model measurement may write VIEWER_USER_DATA\model-cache under the prepared workspace. This existing derived cache is not isolated or cleared; cache/output root isolation does not cover it.',
    'Partial phase/sample evidence is persisted between operations. Heartbeat observations include harness evidence I/O; GC counts do not measure GC pause duration.',
    'First useful results are measured from the worker process start to PageReady plus InspectorReady; .cmd/.vbs shell latency is excluded.',
    'Peak working set includes the Windows PowerShell host and compiled helpers.',
    'Heartbeat is a 50 ms timer probe on the UI message loop; it is not a human usability test.',
    'External/removable-drive numbers are not measured or inferred.'
)
Write-Utf8Json (Join-Path $output 'performance.json') $run

$lines = New-Object 'System.Collections.Generic.List[string]'
$lines.Add('# Candidate performance measurement')
$lines.Add('')
$lines.Add("Evidence label: **$EvidenceLabel**; human review: **no**.")
$lines.Add("Status: **$status**")
$lines.Add('')
$lines.Add("App: $app")
$lines.Add("Checkpoint: $checkpoint")
$lines.Add("Data workspace: $dataRoot")
$lines.Add("Cache: $cache")
$lines.Add('')
$lines.Add('| Budget | Actual | Limit | Pass |')
$lines.Add('| --- | ---: | ---: | --- |')
foreach ($check in $checks) {
    $lines.Add(("| {0} | {1} {2} | {3} {4} | {5} |" -f $check.Budget, $check.Actual, $check.Unit, $check.Limit, $check.Unit, $(if($check.Pass){'pass'}else{'FAIL'})))
}
$lines.Add('')
$lines.Add('| Sample | Cache | First useful (ms) | Search max (ms) | Native max (ms) | Map max (ms) | Model total (ms) | Peak MiB | Heartbeat p95/max (ms) | Cache bytes |')
$lines.Add('| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |')
foreach ($sample in $samples) {
    $model = if ($sample.Model.TotalMs) { [string]$sample.Model.TotalMs } else { 'not sampled' }
    $lines.Add(("| {0} | {1} | {2:N0} | {3:N0} | {4:N0} | {5:N0} | {6} | {7:N1} | {8:N0}/{9:N0} | {10:N0} |" -f `
        $sample.SampleIndex, $sample.CacheState, $sample.Timings.FirstUsefulResultsMs,
        (($sample.SearchSamples | ForEach-Object { $_.Milliseconds } | Measure-Object -Maximum).Maximum),
        (($sample.NativePreviewSamples | ForEach-Object { $_.Milliseconds } | Measure-Object -Maximum).Maximum),
        (($sample.MapPreviewSamples | ForEach-Object { $_.Milliseconds } | Measure-Object -Maximum).Maximum),
        $model, ($sample.WorkingSet.PeakBytes / 1MB), $sample.Heartbeat.P95Ms, $sample.Heartbeat.MaxMs, $sample.CacheBytesAfter))
}
$lines.Add('')
$lines.Add('Limits: cold means fresh startup application cache only; OS disk cache and existing prepared-workspace model cache are not cold-controlled. Model measurement may write VIEWER_USER_DATA\model-cache under the prepared workspace, outside CacheRoot/OutputRoot. Navigation budgets include ALL measured workers. First useful results exclude .cmd/.vbs shell latency. Heartbeat includes evidence I/O and is not a human usability result.')
[IO.File]::WriteAllText((Join-Path $output 'summary.md'), ($lines -join "`r`n"), (New-Object Text.UTF8Encoding($false)))

$checks | Format-Table -AutoSize
Write-Output "PERFORMANCE=$status"
Write-Output "EVIDENCE=$(Join-Path $output 'performance.json')"
if ($status -ne 'Pass') { exit 1 }
exit 0
