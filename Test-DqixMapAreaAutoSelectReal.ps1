<#
.SYNOPSIS
Checks the opt-in "Auto-select 3D map" option against real prepared game data.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process with a validated prepared checkpoint and a
completed AREA_MODEL_MANIFEST summary. All source files are read-only; the test hashes the
original minimap/area archives and manifest files before and after.
#>
[CmdletBinding()]
param([string]$CheckpointPath,[string]$ManifestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with powershell -STA.'}
if(!$CheckpointPath){Write-Host 'SKIP: needs -CheckpointPath <prepared viewer-checkpoint.json>.';exit 0}
if(!(Test-Path -LiteralPath $CheckpointPath -PathType Leaf)){throw "Checkpoint not found: $CheckpointPath"}
if(!$ManifestRoot){$ManifestRoot=Join-Path $PSScriptRoot 'AREA_MODEL_MANIFEST'}
$ManifestRoot=(Resolve-Path -LiteralPath $ManifestRoot).Path
if(!(Test-Path -LiteralPath (Join-Path $ManifestRoot 'dqix-area-model-manifest-summary.json') -PathType Leaf)){throw "Area manifest not found: $ManifestRoot"}
$env:DQIX_AREA_MODEL_MANIFEST=$ManifestRoot
$run=Join-Path $PSScriptRoot ('TEST_MAP_AREA_AUTO_SELECT_REAL.work\'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Assert([string]$Name,[bool]$Pass){if(!$Pass){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Pump([scriptblock]$Ready,[int]$Seconds=90){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while(!(& $Ready)){
        [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15
        if($viewer -and $viewer.MapBrowser -and $viewer.MapBrowser.LastError){throw "Map preview failed: $($viewer.MapBrowser.LastError)"}
        if($clock.Elapsed.TotalSeconds -gt $Seconds){throw 'Map-area auto-select wait timed out.'}
    }
}
function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
function Select-Preview([string]$Identity){
    $viewer.MapBrowser.SelectSource($Identity)
    Pump { $viewer.MapBrowser.CurrentSource -ceq $Identity -and $viewer.MapBrowser.PreviewReady }
}
function Wait-MapView([string]$Expected,[int]$Seconds=90){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($true){
        [Windows.Forms.Application]::DoEvents()
        $mv=$viewer.MapView
        if($mv.CurrentMap -cne $Expected){
            if($clock.Elapsed.TotalSeconds -gt $Seconds){throw "3D map did not load $Expected; selected=$($mv.SelectedMapId); current=$($mv.CurrentMap); status=$($mv.StatusLine)"}
            Start-Sleep -Milliseconds 15; continue
        }
        if($mv.Failed){throw "3D map $Expected failed: $($mv.LastError)"}
        if($mv.Ready){return}
        if($clock.Elapsed.TotalSeconds -gt $Seconds){throw "3D map $Expected not ready; status=$($mv.StatusLine)"}
        Start-Sleep -Milliseconds 15
    }
}
$startupClock=[Diagnostics.Stopwatch]::StartNew()
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$startupMs=$startupClock.ElapsedMilliseconds
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Forms.WindowsFormsSynchronizationContext]::new())
$mapRoot=$startup.DataWorkspace
$realMapFolder=Join-Path $mapRoot 'UNPACKED\data\data\map'
$tempWorkspace=Join-Path $run 'workspace'
$tempMap=Join-Path $tempWorkspace 'UNPACKED\data\data\map'
[void][IO.Directory]::CreateDirectory($tempMap)
[void][IO.Directory]::CreateDirectory((Join-Path $tempWorkspace 'cache'))
foreach($file in @('C01.ambl','C01.amdj','O00.ambl','O00a.amdj','O00b.amdj','F20.ambl','F20.amdj')){Copy-Item -LiteralPath (Join-Path $realMapFolder $file) -Destination (Join-Path $tempMap $file)}
$realObgFolder=Join-Path $mapRoot 'TEXTURE_EXPORT\assets\a006423\export'
$tempObgFolder=Join-Path $tempWorkspace 'TEXTURE_EXPORT\assets\a006423\export'
[void][IO.Directory]::CreateDirectory($tempObgFolder)
foreach($file in @('C01M0001.obg','O00M0001.obg','F20M0001.obg','name0.obg')){Copy-Item -LiteralPath (Join-Path $realObgFolder $file) -Destination (Join-Path $tempObgFolder $file)}
$library=$startup.Library;$library.ModelOptions.Workspace=$tempWorkspace;$library.ModelOptions.CacheDirectory='cache'
$protected=[ordered]@{}
foreach($file in @('dqix-area-model-manifest-summary.json','areas\C01.json','areas\O00a.json','areas\O00b.json','areas\F20.json')){
    $path=Join-Path $ManifestRoot $file
    if(Test-Path -LiteralPath $path -PathType Leaf){$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
foreach($file in @('C01.amdj','C01.ambl','O00.ambl','O00a.amdj','O00b.amdj','F20.ambl','F20.amdj')){
    $path=Join-Path $realMapFolder $file
    if(Test-Path -LiteralPath $path -PathType Leaf){$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
foreach($file in @('C01M0001.obg','O00M0001.obg','F20M0001.obg','name0.obg')){
    $path=Join-Path (Join-Path $mapRoot 'TEXTURE_EXPORT\assets\a006423\export') $file
    if(Test-Path -LiteralPath $path -PathType Leaf){$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
$viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
$viewer.SuppressErrorDialogs=$true;$viewer.AttachMaps($startup.Maps)
try{
    $viewer.Show();Pump {$viewer.PageReady}
    $viewer.NavigateTo('Maps')
    $auto=Control 'AutoSelect3DMap'
    Assert 'Auto-select 3D map option is present and off by default' ($null -ne $auto -and $auto -is [Windows.Forms.CheckBox] -and !$auto.Checked -and !$viewer.MapBrowser.AutoSelect3DMap)
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M0001.obg'
    [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 100;[Windows.Forms.Application]::DoEvents()
    Assert 'With the option off a 2D selection does not select a 3D map' ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapBrowser.StatusText -notlike '*3D map selected*' -and $viewer.MapBrowser.StatusText -like '*Matching zone group: C01M0000 in C01.*')
    $auto.Checked=$true;[Windows.Forms.Application]::DoEvents()
    Wait-MapView 'C01'
    Assert 'Turning auto-select on selects and draws the current C01 map' ($viewer.MapView.SelectedMapId -ceq 'C01' -and $viewer.MapView.CurrentMap -ceq 'C01' -and $viewer.MapView.Ready)
    Assert 'Auto-select names the selected 3D map in the map status' ($viewer.MapBrowser.StatusText -like '*Matching zone group: C01M0000 in C01.*' -and $viewer.MapBrowser.StatusText -like '*3D map selected: C01 (first supported linked 3D area).*')

    $clock=[Diagnostics.Stopwatch]::StartNew()
    Select-Preview 'data\pack_lv5\minimap.gp2 > O00M0001.obg'
    $o00TwoD=$clock.ElapsedMilliseconds
    $clock.Restart();Wait-MapView 'O00a';$o00ThreeD=$clock.ElapsedMilliseconds
    Assert ("Auto-select picks O00a for the shared world-map link [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$viewer.MapView.StatusLine) ($viewer.MapView.SelectedMapId -ceq 'O00a' -and $viewer.MapView.CurrentMap -ceq 'O00a' -and $viewer.MapView.Ready)
    Assert 'Auto-select keeps every shared world-map link visible' ($viewer.MapBrowser.StatusText -like '*Multiple area variants: choose O00a,O00b.*' -and $viewer.MapBrowser.StatusText -like '*3D map selected: O00a (first supported linked 3D area).*' -and $viewer.MapBrowser.StatusText -like '*Other linked 3D areas: O00b.*')
    Write-Host "INFO: auto-select O00a: 2D preview $o00TwoD ms, 3D map ready $o00ThreeD ms, combined $($o00TwoD+$o00ThreeD) ms."

    $clock.Restart()
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M0001.obg'
    $c01TwoD=$clock.ElapsedMilliseconds
    $clock.Restart();Wait-MapView 'C01';$c01ThreeD=$clock.ElapsedMilliseconds
    Assert ("Auto-select chooses C01 for the Stornway minimap and draws its 3D map [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$viewer.MapView.StatusLine) ($viewer.MapView.SelectedMapId -ceq 'C01' -and $viewer.MapView.CurrentMap -ceq 'C01' -and $viewer.MapView.Ready)
    Write-Host "INFO: auto-select C01: 2D preview $c01TwoD ms, 3D map ready $c01ThreeD ms, combined $($c01TwoD+$c01ThreeD) ms."

    Select-Preview 'data\pack_lv5\minimap.gp2 > F20M0001.obg';Pump {$viewer.MapBrowser.StatusText -like '*No 3D map selected*'}
    Assert 'Blocked F20 map reports the blocker plainly without drawing a 3D map' ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapView.StatusLine -like '*F20 (3D blocked: Missing BMBL shared texture bank*' -and !$viewer.MapView.Ready -and $null -eq $viewer.MapView.LastError -and @([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'}).Count -eq 0)
    Select-Preview 'data\pack_lv5\minimap.gp2 > name0.obg'
    Assert ("UI-only minimap under auto-select shows no matching area without an error [sel={0} cur={1} ready={2} status='{3}' mb='{4}' err={5}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$viewer.MapView.StatusLine,$viewer.MapBrowser.StatusText,$viewer.MapView.LastError) ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapView.StatusLine -ceq 'No matching 3D map area for this 2D map.' -and $viewer.MapBrowser.StatusText -like '*No matching 3D map area.*' -and $null -eq $viewer.MapView.LastError)
    $auto.Checked=$false;[Windows.Forms.Application]::DoEvents()
    $autoPrefs=[DqixViewerPreferences]::new((Join-Path $run 'preferences'))
    Assert 'Turning auto-select off is persisted with the view preferences' (!$autoPrefs.MapAreaAutoSelect -and !$autoPrefs.Dark -and !$autoPrefs.LastError)
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M0001.obg'
    [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 100;[Windows.Forms.Application]::DoEvents()
    Assert 'With the option off a 2D selection leaves the 3D map unchanged' ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapBrowser.StatusText -notlike '*3D map selected*')
    $auto.Checked=$true;[Windows.Forms.Application]::DoEvents()
    Wait-MapView 'C01'
    $autoPrefs=[DqixViewerPreferences]::new((Join-Path $run 'preferences'))
    Assert 'Turning auto-select on activates the current C01 link and is persisted' ($viewer.MapView.SelectedMapId -ceq 'C01' -and $viewer.MapView.Ready -and $autoPrefs.MapAreaAutoSelect -and !$autoPrefs.Dark)
}finally{$viewer.Close();$viewer.Dispose()}
$second=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
try{
    $second.SuppressErrorDialogs=$true;$second.AttachMaps($startup.Maps)
    $remembered=$second.Controls.Find('AutoSelect3DMap',$true)[0]
    Assert 'A new viewer keeps the remembered auto-select option on' ($remembered.Checked -and $second.MapBrowser.AutoSelect3DMap)
}finally{$second.Dispose()}
foreach($path in $protected.Keys){Assert "Protected source unchanged: $([IO.Path]::GetFileName($path))" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ceq $protected[$path])}
Write-Host "INFO: startup $startupMs ms; $checks map-area auto-select real-data checks passed. Artifacts: $run"
