[CmdletBinding()]
param([string]$TestRoot, [string]$Workspace)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
if(!$TestRoot){$TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\nav-'+[guid]::NewGuid().ToString('N').Substring(0,6))}
if(Test-Path -LiteralPath $TestRoot){throw 'Navigation TestRoot must be fresh.'}
$run=[IO.Path]::GetFullPath($TestRoot)
$env:DQIX_VIEWER_PROFILE='1'
[void][IO.Directory]::CreateDirectory($run)
$env:TEMP=Join-Path $run 'compiler-work';$env:TMP=$env:TEMP;[void][IO.Directory]::CreateDirectory($env:TEMP)
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$Value})
    if(!$Value){throw "FAIL: $Name"}
}
function Pump([scriptblock]$Ready){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt 120){throw 'Owned UI readiness timed out.'}
        Start-Sleep -Milliseconds 15
    }while($true)
}
function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
function Field($Object,[string]$Name){return ,$Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,NonPublic').GetValue($Object)}
function Key([Windows.Forms.Keys]$Keys){
    $m=[Windows.Forms.Message]::Create($viewer.Handle,0x100,[IntPtr]::Zero,[IntPtr]::Zero)
    $args=[object[]]@($m,$Keys)
    return $viewer.GetType().GetMethod('ProcessCmdKey',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,$args)
}
function Assert-SyntheticLibrary {
    $fixtureAsset=[pscustomobject]@{AssetId='fixture';SourceTexture='marker';PixelHash=('0'*64);Path='marker.png';Width='1';Height='1';Category='UI';OccurrenceCount='1'}
    $fixtureOccurrence=[pscustomobject]@{AssetId='fixture';CanonicalPath=(Join-Path $run 'marker.png');Source='fixture';Kind='tile';SourcePath=(Join-Path $run 'source.bin')}
    $fixture=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($fixtureAsset),[Management.Automation.PSObject[]]@($fixtureOccurrence),$run,[string[]]@())
    Assert 'Normalized absolute path fast path retains the complete canonical/source protection scope' ($fixture.ProtectedDirectories.Contains($run) -and $fixture.ById['fixture'].OccurrenceCount -eq 1)
    $fixtureOccurrence.CanonicalPath='.\marker.png'
    $fixture=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($fixtureAsset),[Management.Automation.PSObject[]]@($fixtureOccurrence),$run,[string[]]@())
    Assert 'Different relative spelling still undergoes normalization and resolves the same identity' ($fixture.ById['fixture'].Path -eq (Join-Path $run 'marker.png'))
    $fixtureOccurrence.CanonicalPath='wrong.png';$rejected=$false
    try{$null=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($fixtureAsset),[Management.Automation.PSObject[]]@($fixtureOccurrence),$run,[string[]]@())}catch{$rejected=$_.Exception.ToString().Contains('Occurrence path differs')}
    Assert 'A different canonical path is still rejected, never authorized by a cached normalization' $rejected
}
$defaultCheckpoint=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'
$workspacePath=''
if(![string]::IsNullOrWhiteSpace($Workspace)){$workspacePath=$Workspace}
elseif(![string]::IsNullOrWhiteSpace($env:DQIX_WORKSPACE)){$workspacePath=$env:DQIX_WORKSPACE}
$checkpointPath='';$checkpointReason=''
if($workspacePath){
    if(!(Test-Path -LiteralPath $workspacePath -PathType Container)){$checkpointReason="prepared workspace '$workspacePath' is not present"}
    else{
        try{
            . (Join-Path $PSScriptRoot 'DqixWorkspace.ps1')
            $checkpointPath=Find-DqixCheckpoint $workspacePath
            if(!$checkpointPath){$checkpointReason="no prepared checkpoint was found in workspace '$workspacePath'"}
        }catch{$checkpointReason="workspace '$workspacePath' is not a usable prepared workspace: $($_.Exception.Message)"}
    }
}elseif(Test-Path -LiteralPath $defaultCheckpoint -PathType Leaf){$checkpointPath=$defaultCheckpoint}
else{$checkpointReason="no prepared checkpoint is present (default '$defaultCheckpoint' is missing; use -Workspace or DQIX_WORKSPACE to name a prepared workspace)"}
if(!$checkpointPath){
    Add-Type -AssemblyName System.Windows.Forms
    if(!('DqixViewerLibrary' -as [type])){ & "$PSScriptRoot\CompileAll2.ps1" 6>$null | Out-Null }
    Assert-SyntheticLibrary
    [ordered]@{Status='skipped';Assertions=$checks.Count;SyntheticAssertions=$checks.Count;SkipReason=$checkpointReason;Checks=$checks.ToArray()}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding UTF8
    Write-Output ('SKIPPED: ' + $checkpointReason)
    return
}
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpointPath -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$testModelCache=Join-Path $startup.DataWorkspace ('VIEWER_USER_DATA\navigation-test-'+[guid]::NewGuid().ToString('N'))
if(Test-Path -LiteralPath $testModelCache){throw 'Navigation test model-cache root must be fresh.'}
$library=$startup.Library;$library.ModelOptions.CacheDirectory=$testModelCache
$viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
$viewer.SuppressErrorDialogs=$true;$viewer.AttachMaps($startup.Maps)
$primary=$null
try{
    $viewer.Show();Pump {$viewer.PageReady}
    Assert 'All Files is the default opening section' ($viewer.ActiveSection -eq 'All Files')
    $viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
    Assert-SyntheticLibrary
    Assert 'Textures launches with 100 painted thumbnails and real native inspection' ($viewer.ActiveSection -eq 'Textures' -and (Control 'Textures').Rows.Count -eq 100 -and $viewer.InspectorReady)
    Assert 'Model indexing and WPF stay lazy at native readiness' ($null -eq $viewer.ModelBrowser)
    Assert 'The left navigation column is gone and the six top menus route every viewer' (!(Control 'BrowseMode').Visible -and !(Control 'AssetNavigation').Visible -and ((Field $viewer 'mainMenu').Items.Count -eq 6))
    Assert 'Search keyboard accelerator focuses only the shared search' ((Key ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::F)) -and (Control 'Search').Focused)
    $search=Control 'Search';$search.Text='field_satori';Pump {$viewer.VisibleResultCount -eq 8 -and $viewer.PageReady}
    $grid=Control 'Textures';$grid.Rows[2].Selected=$true;Pump {$viewer.InspectedAssetId -eq $grid.Rows[2].Tag.Id -and $viewer.InspectorReady}
    $textureId=$viewer.InspectedAssetId;$viewer.Selection.Set($library.Items[0].Id,$true)
    $category=Field $viewer 'category';$category.SelectedItem='UI';Pump {$viewer.PageReady}
    $textureId=$viewer.InspectedAssetId
    [DqixViewerTrace]::Reset()
    $settle=[Diagnostics.Stopwatch]::StartNew()
    $search.Text='field_satori.spr';$category.SelectedItem='(All)'
    Pump {$settle.ElapsedMilliseconds -gt 350 -and $viewer.PageReady}
    $trace=[DqixViewerTrace]::Snapshot()
    Assert 'Pending search plus category change performs exactly one effective query and render' (@($trace|Where-Object {$_.Phase -eq 'chrome.refresh-matches'}).Count -eq 1 -and @($trace|Where-Object {$_.Phase -eq 'results.render-page'}).Count -eq 1)
    Assert 'Filter coalescing preserves the complete source matches and original-image inspection' ($viewer.VisibleResultCount -eq 8 -and $viewer.InspectorReady -and $viewer.CurrentSpriteSource -eq 'data\bin\icon.nsarc > field_satori.spr')
    [DqixViewerTrace]::Reset();$settle.Restart()
    $search.Text='field';$search.Text='field_satori.spr';$search.Text='field_satori'
    Pump {$settle.ElapsedMilliseconds -gt 350 -and $viewer.PageReady}
    Assert 'Rapid shared-search edits coalesce to one final query without stale rows' (@([DqixViewerTrace]::Snapshot()|Where-Object {$_.Phase -eq 'chrome.refresh-matches'}).Count -eq 1 -and $viewer.VisibleResultCount -eq 8)
    $sourceFilter=Field $viewer 'sourceFilter'
    [DqixViewerTrace]::Reset();$settle.Restart()
    $search.Text='SATORI';$sourceFilter.SelectedItem='data\bin\icon.nsarc > field_satori.spr'
    Pump {$settle.ElapsedMilliseconds -gt 350 -and $viewer.PageReady}
    Assert 'Pending search plus source change performs exactly one effective query' (@([DqixViewerTrace]::Snapshot()|Where-Object {$_.Phase -eq 'chrome.refresh-matches'}).Count -eq 1 -and $sourceFilter.SelectedIndex -gt 0 -and $viewer.VisibleResultCount -eq 8)
    $sourceFilter.SelectedIndex=0;$search.Text='field_satori';$category.SelectedItem='UI';Pump {$viewer.PageReady}
    $textureId=$viewer.InspectedAssetId
    $viewer.NavigateTo('Sprites');Pump {$viewer.PageReady}
    Assert 'First sprite visit has an independent empty query and results' ($search.Text -eq '' -and $viewer.VisibleResultCount -eq $library.Sprites.Count -and $library.Sprites.Count -gt 0)
    (Control 'NextPage').PerformClick();Pump {$viewer.PageReady}
    $spritePage=$viewer.CurrentPage;$spriteSource=$viewer.CurrentSpriteSource
    $frame=Control 'Frame';$frame.Value=[Math]::Min(1,$frame.Maximum);$sourceFrame=$viewer.DisplayedSourceFrame
    (Control 'PreviewUpdateRate').Value=240
    (Control 'AdvancedAnimation').PerformClick()
    $spriteCanvas=Control 'AssembledSpritePreview';$spriteCanvas.Zoom=4
    $viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
    Assert 'Textures restores query, category, inspected identity and shared picks' ($search.Text -eq 'field_satori' -and $category.SelectedItem -eq 'UI' -and $viewer.InspectedAssetId -eq $textureId -and $viewer.Selection.Count -eq 1)
    $viewer.NavigateTo('Sprites');Pump {$viewer.PageReady}
    Assert 'Sprites restores page, source, frame, 4x speed, zoom and advanced tools' ($viewer.CurrentPage -eq $spritePage -and $viewer.CurrentSpriteSource -eq $spriteSource -and $viewer.DisplayedSourceFrame -eq $sourceFrame -and (Control 'PreviewUpdateRate').Value -eq 240 -and $spriteCanvas.Zoom -eq 4 -and (Control 'AnimationAdvancedPanel').Visible)
    [DqixViewerTrace]::Reset()
    [Windows.Forms.DataGridView].GetMethod('OnSelectionChanged',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($grid,@([EventArgs]::Empty))
    Assert 'Inactive native-grid selection events never queue inspection in Sprites' (@([DqixViewerTrace]::Snapshot()|Where-Object {$_.Phase -eq 'inspection.native' -or $_.Phase -eq 'inspection.sprite'}).Count -eq 0 -and $viewer.CurrentSpriteSource -eq $spriteSource)
    Assert 'Section switching pauses approximate playback without changing the chosen frame' (!$viewer.IsInspectionPlaying -and $viewer.DisplayedSourceFrame -eq $sourceFrame)
    $search.Text='field_satori';Pump {$viewer.VisibleResultCount -eq 1 -and $viewer.PageReady}
    (Control 'SelectSpriteTextures').PerformClick()
    Assert 'Sprite selection adds original images, never its assembled render' ($viewer.Selection.Count -ge 8 -and $viewer.Selection.Count -le 9 -and (Control 'ExportOriginals').Text -eq 'Export selected PNGs...')
    $viewer.SaveWindowImage((Join-Path $run 'sprites.png'))
    $picks=$viewer.Selection.AssetIds()
    Assert 'Keyboard section accelerator reaches Maps' (Key ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::D3))
    Assert 'Maps hides inapplicable evidenced image filters and duplicate search' (!(Field $viewer 'categoryGroup').Visible -and !(Control 'MapSearch').Visible)
    [DqixViewerTrace]::Reset()
    $oldValue=$grid.Rows[0].Cells[0].Value
    $grid.Rows[0].Cells[0].Value=!([bool]$oldValue)
    [Windows.Forms.DataGridView].GetMethod('OnSelectionChanged',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($grid,@([EventArgs]::Empty))
    Assert 'Hidden native-grid checkbox and selection events cannot change the basket or inspect while Maps is active' ($viewer.Selection.Count -eq $picks.Length -and @([DqixViewerTrace]::Snapshot()|Where-Object {$_.Phase -eq 'inspection.native'}).Count -eq 0)
    [DqixViewerTrace]::Reset()
    $search.Text='F01';Pump {$viewer.MapBrowser.Query -eq 'F01' -and $viewer.MapBrowser.VisibleSourceCount -gt 0}
    Assert 'Small map-source index queries immediately once with no shared debounce or duplicate effective filter' (@([DqixViewerTrace]::Snapshot()|Where-Object {$_.Phase -eq 'map.filter'}).Count -eq 1 -and @([DqixViewerTrace]::Snapshot()|Where-Object {$_.Phase -eq 'chrome.debounce.tick'}).Count -eq 0)
    $mapIdentity='data\pack_lv5\minimap.gp2 > F01M0001.obg'
    $viewer.MapBrowser.SelectSource($mapIdentity);Pump {$viewer.MapBrowser.PreviewReady}
    $viewer.SaveWindowImage((Join-Path $run 'maps.png'))
    (Control 'MapTile').Value=7
    (Control 'ShowDetails').PerformClick()
    Assert 'Map technical hash and offsets appear only on request in Details' ((Control 'MapDetails').Visible -and $viewer.MapBrowser.DetailsText.Contains('SHA256:') -and $viewer.MapBrowser.DetailsText.Contains('offset'))
    $inspectMap=Control 'InspectMapTile'
    if($inspectMap.Enabled){
        $inspectMap.PerformClick();Pump {$viewer.InspectorReady}
        Assert 'Original tile crosslink returns to Textures without clearing its query or picks' ($viewer.ActiveSection -eq 'Textures' -and $search.Text -eq 'field_satori' -and $viewer.Selection.Count -eq $picks.Length)
    }else{
        $mapRow=$startup.Maps|Where-Object {[DqixViewerLibrary]::Field($_,'Source') -eq $mapIdentity}|Select-Object -First 1
        Assert 'Map with no admitted native tile stays preview only and offers no native crosslink' ($null -ne $mapRow -and [DqixViewerLibrary]::Field($mapRow,'Disposition') -eq 'source-preview-only' -and $viewer.ActiveSection -eq 'Maps' -and $viewer.MapBrowser.DetailsText -match 'not admitted')
        $viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
    }
    $viewer.NavigateTo('Maps')
    Assert 'Returning to Maps preserves query, source, tile and completed preview' ($search.Text -eq 'F01' -and $viewer.MapBrowser.CurrentSource -eq $mapIdentity -and (Control 'MapTile').Value -eq 7 -and $viewer.MapBrowser.PreviewReady)
    $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > name0.obg');Pump {$viewer.MapBrowser.PreviewReady}
    Assert 'Preview-only map honors its disposition and offers no native selection link' ($viewer.MapBrowser.StatusText.StartsWith('Preview only') -and !(Control 'InspectMapTile').Enabled -and $viewer.MapBrowser.DetailsText -match 'Japanese|NonEnglish|excluded|withheld|source-preview-only|not admitted')
    $map=Field $viewer.MapBrowser 'current';$originalPath=$map.Path
    $map.Path=Join-Path $run 'absent-map.obg'
    (Control 'MapSource').SelectedIndex=-1;$viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > name0.obg')
    Pump {
        $viewer.MapBrowser.LastError -and
        !$viewer.MapBrowser.PreviewReady -and
        $viewer.MapBrowser.StatusText.StartsWith('Preview unavailable:')
    }
    Assert ("Map failure is explicit, with no old preview passing as Ready: "+$viewer.MapBrowser.StatusText) (!$viewer.MapBrowser.PreviewReady -and $viewer.MapBrowser.StatusText.StartsWith('Preview unavailable:'))
    $map.Path=$originalPath
    $viewer.MapBrowser.SelectSource($mapIdentity)
    $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > O00M0001.obg');Pump {$viewer.MapBrowser.PreviewReady}
    Assert 'Delayed map result cannot replace the latest source' ($viewer.MapBrowser.CurrentSource -eq 'data\pack_lv5\minimap.gp2 > O00M0001.obg')
    $viewer.NavigateTo('Models');Pump {$viewer.ModelBrowser.IndexReady -and !$viewer.ModelBrowser.IsBusy}
    Assert 'Models indexes all contexts lazily with shared search only' ($viewer.ModelBrowser.IndexReady -and $viewer.ModelBrowser.IndexCount -eq @($viewer.ModelBrowser.Index.Contexts).Count -and $viewer.ModelBrowser.IndexCount -gt 0 -and !(Control 'ModelSearch').Visible)
    Assert 'Models shares the paging buttons and limits the first page to 100' ((Control 'PreviousPage').Visible -and (Control 'NextPage').Visible -and !(Control 'PreviousPage').Enabled -and (Control 'NextPage').Enabled -and $viewer.ModelBrowser.VisibleContextCount -eq 100)
    (Control 'NextPage').PerformClick()
    Assert 'Shared Next button advances the model page' ($viewer.ModelBrowser.PageIndex -eq 1 -and (Control 'PreviousPage').Enabled)
    $viewer.NavigateTo('Textures');$viewer.NavigateTo('Models')
    Assert 'Model page survives switching tabs' ($viewer.ModelBrowser.PageIndex -eq 1)
    (Control 'PreviousPage').PerformClick()
    Assert 'Shared Previous button returns to the first model page' ($viewer.ModelBrowser.PageIndex -eq 0 -and !(Control 'PreviousPage').Enabled)
    $search.Text='np028a';Pump {$viewer.ModelBrowser.Query -eq 'np028a' -and $viewer.ModelBrowser.VisibleContextCount -gt 0}
    $context=$viewer.ModelBrowser.Index.Contexts|Where-Object {$_.Source -match 'np028a\.nsbmd$' -and $_.AssetIds.Count -gt 0}|Select-Object -First 1
    $viewer.ModelBrowser.SelectContext($context.Id);$viewer.ModelBrowser.StartPreview($false)
    $viewer.NavigateTo('Maps');Pump {$viewer.ModelBrowser.ActiveWorkers -eq 0}
    Assert 'Leaving Models cancels conversion and discards stale results' (!$viewer.ModelBrowser.IsBusy -and $null -eq $viewer.ModelBrowser.CurrentResult)
    $viewer.NavigateTo('Models');$viewer.ModelBrowser.StartPreview($false);Pump {!$viewer.ModelBrowser.IsBusy}
    Assert 'Show model retains strict supported static behavior' ($null -ne $viewer.ModelBrowser.CurrentResult -and $viewer.ModelBrowser.StatusText -match 'Preview only|Some textures unavailable')
    $viewer.SaveWindowImage((Join-Path $run 'models-controls.png'))
    $viewer.ModelBrowser.Orbit(0.3,0.2);$viewer.ModelBrowser.Zoom(0.85);$camera=$viewer.ModelBrowser.CameraPosition
    $modelContext=$viewer.ModelBrowser.CurrentContext.Id
    $viewer.NavigateTo('Textures');Pump {$viewer.PageReady};$viewer.NavigateTo('Models')
    Assert 'Loaded model context, camera and global selection survive section roundtrip' ($viewer.ModelBrowser.CurrentContext.Id -eq $modelContext -and $viewer.ModelBrowser.CameraPosition -eq $camera -and $viewer.Selection.Count -eq $picks.Length)
    (Control 'ShowDetails').PerformClick()
    Assert 'Full model bindings and guarded cache controls remain in Details' ((Control 'ModelProvenance').Visible -and (Control 'RebuildModel').Visible -and $viewer.ModelBrowser.ProvenanceText.Contains($context.NativeSHA256))
    $viewer.NavigateTo('Textures');$search.Text='there_is_no_such_asset_123';Pump {$viewer.VisibleResultCount -eq 0}
    Assert 'Empty search is empty, not a success-shaped fallback, and picks stay global' ($grid.Rows.Count -eq 0 -and !$viewer.InspectorReady -and $viewer.Selection.Count -eq $picks.Length)
    $search.Text='field_satori';$viewer.NavigateTo('Sprites');$viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
    Assert 'Search/section race restores the requested section, not stale rows' ($viewer.ActiveSection -eq 'Textures' -and $search.Text -eq 'field_satori' -and $viewer.VisibleResultCount -eq 8 -and $viewer.InspectorReady)
    $viewer.Width=980;$viewer.Height=650;[Windows.Forms.Application]::DoEvents()
    $button=Control 'ExportOriginals';$bounds=$viewer.RectangleToClient($button.RectangleToScreen($button.ClientRectangle))
    Assert 'Minimum 980x650 window keeps the persistent native export basket visible' ($button.Visible -and $viewer.ClientRectangle.Contains($bounds))
    $viewer.SaveWindowImage((Join-Path $run 'minimum-window.png'))
    foreach($scale in @(1.25,1.5)){
        $viewer.Scale([Drawing.SizeF]::new($scale,$scale));[Windows.Forms.Application]::DoEvents()
        Assert "Font autoscaling layout $scale keeps the menus/search/basket available" (!(Control 'AssetNavigation').Visible -and $search.Visible -and $button.Visible -and $viewer.AutoScaleMode -eq 'Font')
    }
    $viewer.SaveWindowImage((Join-Path $run 'font-scaled-layout.png'))
    $viewer.NavigateTo('Models');$viewer.ModelBrowser.StartPreview($true);$browser=$viewer.ModelBrowser;$viewer.Close()
    if(!$viewer.IsDisposed){$viewer.Dispose()}
    Pump {$browser.ActiveWorkers -eq 0}
    Assert 'Closing an owned window cancels pending work and disposes the WPF host' ($viewer.IsDisposed -and $browser.IsDisposed -and $browser.ActiveWorkers -eq 0)
    [ordered]@{Status='passed';Assertions=$checks.Count;ArtifactDirectory=$run;Scope='Owned WinForms/WPF window, isolated selections/model cache; font scaling simulated, physical per-monitor DPI not claimed';Checks=$checks.ToArray()}|ConvertTo-Json -Depth 8|Set-Content (Join-Path $run 'summary.json') -Encoding UTF8
    Write-Output "$($checks.Count) navigation assertions passed: $run"
}catch{
    $primary=$_
    throw
}finally{
    if($primary){
        try{
            [ordered]@{Status='failed';Assertions=$checks.Count;Checks=$checks.ToArray();Error=$primary.Exception.ToString()} |
                ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'failure.json') -Encoding UTF8
        }catch{ Write-Warning "Could not write navigation failure evidence: $($_.Exception.Message)" }
    }
    try{
        if($viewer -and !$viewer.IsDisposed){$viewer.Dispose()}
        if($library -and $library.Catalog){$library.Catalog.Dispose()}
    }catch{
        if($null -eq $primary){throw}
        Write-Warning "Cleanup after navigation-test failure: $($_.Exception.Message)"
    }
    # This unique model-cache subtree is the only generated model output inside the
    # checkpoint's declared DataWorkspace. It is test-owned; never clear the
    # sibling/existing VIEWER_USER_DATA cache or the prepared source/manifests.
    if($testModelCache -and (Test-Path -LiteralPath $testModelCache)){Remove-Item -LiteralPath $testModelCache -Recurse -Force -ErrorAction Stop}
}
