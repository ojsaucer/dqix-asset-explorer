[CmdletBinding()]
param([ValidateSet('before','after')][string]$Phase='before',[switch]$Profile,[switch]$NavigationOnly,[string]$OutputRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'STA required.'}
$root=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\viewer-redesign-20261013\attempt-v2'
if($OutputRoot){$root=[IO.Path]::GetFullPath($OutputRoot)}
if($Profile){$env:DQIX_VIEWER_PROFILE='1'}else{$env:DQIX_VIEWER_PROFILE=$null}
$run=Join-Path $root ("operations-$Phase-"+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$env:TEMP=Join-Path $run 'compiler-work';$env:TMP=$env:TEMP
[void][IO.Directory]::CreateDirectory($env:TEMP)
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath "$PSScriptRoot\TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json" -CacheDirectory "$PSScriptRoot\VIEWER_USER_DATA\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$library=$startup.Library
$startupTrace=@()
if($Profile){$startupTrace=[DqixViewerTrace]::Snapshot()}
$library.ModelOptions.CacheDirectory=Join-Path $run 'model-cache'
$viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
$viewer.SuppressErrorDialogs=$true;$viewer.AttachMaps($startup.Maps)
if($Profile){$startupTrace=[DqixViewerTrace]::Snapshot()}
$results=[Collections.Generic.List[object]]::new()
function Pump([scriptblock]$Ready){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt 180){throw 'Operation timed out.'}
        Start-Sleep -Milliseconds 10
    }while($true)
}
function MeasureOperation([string]$Name,[scriptblock]$Action,[scriptblock]$Ready){
    if($Profile){[DqixViewerTrace]::Reset()}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    & $Action
    Pump $Ready
    $watch.Stop()
    $record=[ordered]@{Operation=$Name;Milliseconds=$watch.Elapsed.TotalMilliseconds}
    if($Profile){
        $record.Trace=[DqixViewerTrace]::Snapshot()
        $record.DroppedTraceRecords=[DqixViewerTrace]::Dropped
    }
    $results.Add([pscustomobject]$record)
}
function Section([string]$Name){
    if($Phase -eq 'after'){$viewer.NavigateTo($Name)}
    elseif($Name -eq 'Models'){$viewer.OpenModels()}
    elseif($Name -eq 'Maps'){$viewer.Controls.Find('InspectorTabs',$true)[0].SelectedTab=$viewer.Controls.Find('InspectorTabs',$true)[0].TabPages['MapTab']}
    else{$viewer.Controls.Find('BrowseMode',$true)[0].SelectedIndex=([int]($Name -eq 'Sprites'))}
}
try{
    $viewer.Show();Pump {$viewer.InspectorReady}
    $search=$viewer.Controls.Find('Search',$true)[0]
    $grid=$viewer.Controls.Find('Textures',$true)[0]
    Section 'Sprites';$search.Text='field_satori';Pump {$viewer.VisibleResultCount -eq 1 -and $viewer.SpriteReady}
    Section 'Textures';$search.Text='';Pump {$viewer.VisibleResultCount -eq 113340 -and $viewer.InspectorReady}
    MeasureOperation 'textures-search-book-painted-inspection' {$search.Text='field_satori'} {$viewer.VisibleResultCount -eq 8 -and $viewer.InspectorReady -and $viewer.SpriteReady -and $viewer.CurrentSpriteSource -eq 'data\bin\icon.nsarc > field_satori.spr' -and @($grid.Rows|Where-Object {$null -eq $_.Cells['Thumbnail'].Value}).Count -eq 0}
    for($i=1;$i -le 3;$i++){
        MeasureOperation "switch-sprites-$i" {Section 'Sprites'} {$viewer.VisibleResultCount -eq 1 -and $viewer.SpriteReady}
        MeasureOperation "switch-textures-$i" {Section 'Textures'} {$viewer.VisibleResultCount -eq 8 -and $viewer.InspectorReady}
        if($Phase -eq 'after'){Write-Output ($viewer.LastNavigationTimings|ConvertTo-Json -Compress)}
    }
    MeasureOperation 'maps-search' {
        Section 'Maps'
        if($Phase -eq 'after'){$search.Text='F01'}else{$viewer.Controls.Find('MapSearch',$true)[0].Text='F01'}
    } {$viewer.Controls.Find('MapSource',$true)[0].Items.Count -gt 0 -and $viewer.Controls.Find('MapSource',$true)[0].Items.Count -lt 268}
    $map=$startup.Maps|Where-Object {[DqixViewerLibrary]::Field($_,'Name') -like '*F01*'}|Select-Object -First 1
    $identity=[DqixViewerLibrary]::Field($map,'Source')
    MeasureOperation 'maps-first-preview' {$viewer.MapBrowser.SelectSource($identity)} {$viewer.MapBrowser.PreviewReady}
    MeasureOperation 'maps-repeat-preview' {$viewer.Controls.Find('MapSource',$true)[0].SelectedIndex=-1;$viewer.MapBrowser.SelectSource($identity)} {$viewer.MapBrowser.PreviewReady}
    if($Profile){
        MeasureOperation 'diagnostic-map-query-with-selected-source' {$search.Text='dqix-nonmatching-probe'} {$viewer.MapBrowser.VisibleSourceCount -eq 0}
        Section 'Textures'
        $category=$viewer.GetType().GetField('category',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer)
        $settle=[Diagnostics.Stopwatch]::new()
        MeasureOperation 'diagnostic-pending-search-then-category' {$settle.Start();$search.Text='field_satori.spr';$category.SelectedItem='UI'} {$settle.ElapsedMilliseconds -gt 350 -and $viewer.InspectorReady}
    }
    $context=$null
    if(!$NavigationOnly){
    MeasureOperation 'models-index' {Section 'Models';$viewer.ModelBrowser.UseSelectedTextureOnly($false)} {$viewer.ModelBrowser.IndexReady -and !$viewer.ModelBrowser.IsBusy}
    $context=$viewer.ModelBrowser.Index.Contexts|Where-Object {$_.Source -match 'np028a\.nsbmd$' -and $_.AssetIds.Count -gt 0}|Select-Object -First 1
    if($null -eq $context){throw 'Identical NPC workload absent.'}
    MeasureOperation 'models-first-preview' {$viewer.ModelBrowser.SelectContext($context.Id);$viewer.ModelBrowser.StartPreview($false)} {!$viewer.ModelBrowser.IsBusy}
    if($null -eq $viewer.ModelBrowser.CurrentResult){throw $viewer.ModelBrowser.LastError}
    MeasureOperation 'models-verified-cached-preview' {$viewer.ModelBrowser.StartPreview($false)} {!$viewer.ModelBrowser.IsBusy}
    if(!$viewer.ModelBrowser.CurrentResult.CacheHit){throw 'Expected verified cache reuse.'}
    }
    $viewer.Refresh()
    $identity=$null;$nativeHash=$null
    if($null -ne $context){$identity=$context.Id;$nativeHash=$context.NativeSHA256}
    $runtime=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'Dqix*.cs'|ForEach-Object{[ordered]@{Name=$_.Name;SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}})
    [ordered]@{Status='passed';Phase=$Phase;Profile=[bool]$Profile;NavigationOnly=[bool]$NavigationOnly;CacheState=$startup.CacheState;StartupTrace=$startupTrace;Runtime=$runtime;AllocationScope='When profiling: .NET Framework AppDomain allocated-memory counter, all threads, may update at GC boundaries; no forced GC. Nested trace durations overlap and are not additive.';Workload='Full cohort; field_satori query and painted thumbnails/inspection; three native/sprite round trips; F01 source query and preview; optional admitted np028a index/first/cached model preview only when NavigationOnly=false. Profiling additionally executes separately named event-race diagnostics, never used as operation acceptance timings.';CanonicalAssets=$library.Items.Count;Occurrences=$library.OccurrenceCount;Sprites=$library.Sprites.Count;Maps=$viewer.MapBrowser.SourceCount;ModelContext=$identity;ModelNativeSHA256=$nativeHash;Operations=$results.ToArray();PeakBytes=(Get-Process -Id $PID).PeakWorkingSet64}|ConvertTo-Json -Depth 12|Set-Content (Join-Path $run 'measurements.json') -Encoding UTF8
    $results|Format-Table -AutoSize
    Write-Output $run
}finally{
    $viewer.Close();$viewer.Dispose();$library.Catalog.Dispose()
}
