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
        [Windows.Forms.Application]::DoEvents();[Threading.SynchronizationContext]::SetSynchronizationContext($uiSync);Start-Sleep -Milliseconds 15
        if($viewer -and $viewer.MapBrowser -and $viewer.MapBrowser.LastError){throw "Map preview failed: $($viewer.MapBrowser.LastError)"}
        if($clock.Elapsed.TotalSeconds -gt $Seconds){throw 'Map-area auto-select wait timed out.'}
    }
}
function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
function Select-Preview([string]$Identity){
    $viewer.MapBrowser.SelectSource($Identity)
    Pump { $viewer.MapBrowser.CurrentSource -ceq $Identity -and $viewer.MapBrowser.PreviewReady -and $viewer.MapBrowser.StatusText -like 'Preview only*' }
}
function Wait-MapView([string]$Expected,[int]$Seconds=90){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($true){
        [Windows.Forms.Application]::DoEvents();[Threading.SynchronizationContext]::SetSynchronizationContext($uiSync)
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
$uiSync=[Windows.Forms.WindowsFormsSynchronizationContext]::new(); [Threading.SynchronizationContext]::SetSynchronizationContext($uiSync)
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
    $o00Status=$viewer.MapView.StatusLine
    Assert ("Auto-select picks O00a for the shared world-map link [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$o00Status) ($viewer.MapView.SelectedMapId -ceq 'O00a' -and $viewer.MapView.CurrentMap -ceq 'O00a' -and $viewer.MapView.Ready)
    Assert 'Auto-select keeps every shared world-map link visible' ($viewer.MapBrowser.StatusText -like '*Multiple area variants: choose O00a,O00b.*' -and $viewer.MapBrowser.StatusText -like '*3D map selected: O00a (first supported linked 3D area).*' -and $viewer.MapBrowser.StatusText -like '*Other linked 3D areas: O00b.*')
    Write-Host "INFO: auto-select O00a: 2D preview $o00TwoD ms, 3D map ready $o00ThreeD ms, combined $($o00TwoD+$o00ThreeD) ms; status='$o00Status'"

    $clock.Restart()
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M0001.obg'
    $c01TwoD=$clock.ElapsedMilliseconds
    $clock.Restart();Wait-MapView 'C01';$c01ThreeD=$clock.ElapsedMilliseconds
    $c01Status=$viewer.MapView.StatusLine
    Assert ("Auto-select chooses C01 for the Stornway minimap and draws its 3D map [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$c01Status) ($viewer.MapView.SelectedMapId -ceq 'C01' -and $viewer.MapView.CurrentMap -ceq 'C01' -and $viewer.MapView.Ready)
    Write-Host "INFO: auto-select C01: 2D preview $c01TwoD ms, 3D map ready $c01ThreeD ms, combined $($c01TwoD+$c01ThreeD) ms; status='$c01Status'"

    $clock.Restart()
    Select-Preview 'data\pack_lv5\minimap.gp2 > F20M0001.obg'
    $f20TwoD=$clock.ElapsedMilliseconds
    $clock.Restart();Wait-MapView 'F20';$f20ThreeD=$clock.ElapsedMilliseconds
    $f20Status=$viewer.MapView.StatusLine
    Assert ("Auto-select loads F20 through the recorded F020M00T1 -> F20M00T1 bank alias [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$f20Status) ($viewer.MapView.SelectedMapId -ceq 'F20' -and $viewer.MapView.CurrentMap -ceq 'F20' -and $viewer.MapView.Ready -and $f20Status -like 'F20:*' -and $viewer.MapBrowser.StatusText -like '*3D map selected: F20 (first supported linked 3D area).*' -and $viewer.MapBrowser.StatusText -notlike '*3D blocked*' -and $null -eq $viewer.MapView.LastError)
    Write-Host "INFO: auto-select F20: 2D preview $f20TwoD ms, 3D map ready $f20ThreeD ms, combined $($f20TwoD+$f20ThreeD) ms; status='$f20Status'"
    Select-Preview 'data\pack_lv5\minimap.gp2 > name0.obg'
    Pump {$viewer.MapView.StatusLine -ceq 'No matching 3D map area for this 2D map.' -and $viewer.MapBrowser.StatusText -like '*No matching 3D map area.*'}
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
# Reproduce Jay's workspace: no AREA_MODEL_MANIFEST in the workspace and none named by the environment.
$savedManifest=$env:DQIX_AREA_MODEL_MANIFEST
$fault=$null
try{
    $env:DQIX_AREA_MODEL_MANIFEST=$null
    $realCodeDirectory=$library.ModelOptions.CodeDirectory
    $realConverterPath=$library.ModelOptions.ConverterPath
    $emptyCode=Join-Path $run 'empty-code';[void][IO.Directory]::CreateDirectory($emptyCode)
    foreach($helperName in $library.ModelOptions.HelperHashes.Keys){Copy-Item -LiteralPath (Join-Path $realCodeDirectory $helperName) -Destination (Join-Path $emptyCode $helperName)}
    $converterCandidate=Join-Path $realCodeDirectory 'apicula-latest-windows\apicula.exe'
    if(Test-Path -LiteralPath $converterCandidate -PathType Leaf){$library.ModelOptions.ConverterPath=$converterCandidate}
    $library.ModelOptions.CodeDirectory=$emptyCode
    $fault=[DqixTextureViewer]::new($library,(Join-Path $run 'fault\selections-missing-manifest'))
    $fault.SuppressErrorDialogs=$true;$fault.AttachMaps($startup.Maps)
    $fault.Show();Pump {$fault.PageReady}
    $fault.NavigateTo('Maps')
    $faultAuto=$fault.Controls.Find('AutoSelect3DMap',$true)[0]
    Assert 'A manifest-free workspace shows the Auto-select 3D map switch off by default' ($null -ne $faultAuto -and $faultAuto -is [Windows.Forms.CheckBox] -and !$faultAuto.Checked -and !$fault.MapBrowser.AutoSelect3DMap)
    $fault.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > C01M0001.obg')
    Pump {$fault.MapBrowser.CurrentSource -ceq 'data\pack_lv5\minimap.gp2 > C01M0001.obg' -and $fault.MapBrowser.PreviewReady -and $fault.MapBrowser.StatusText -like 'Preview only*'}
    Assert 'The manifest-free workspace still previews the 2D C01 minimap' ($fault.MapBrowser.PreviewReady -and !$fault.MapBrowser.LastError)
    Assert 'With auto-select off the 3D panel stays unchanged in the manifest-free workspace' ($null -eq $fault.MapView.SelectedMapId -and $fault.MapView.StatusLine -notlike '*AREA_MODEL_MANIFEST*')
    Assert 'The 3D map panel itself lists and draws C01 in the manifest-free workspace with auto-select off' ($fault.MapView.HasMap('C01') -and $fault.MapView.SelectMap('C01'))
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($true){
        [Windows.Forms.Application]::DoEvents()
        if($fault.MapView.CurrentMap -ceq 'C01' -and $fault.MapView.Ready){break}
        if($fault.MapView.Failed){throw "Manual C01 3D map failed: $($fault.MapView.LastError)"}
        if($clock.Elapsed.TotalSeconds -gt 90){throw "Manual C01 3D map not ready: $($fault.MapView.StatusLine)"}
        Start-Sleep -Milliseconds 20
    }
    Assert 'The manifest-free workspace 3D panel status reports C01 drawn' ($fault.MapView.CurrentMap -ceq 'C01' -and $fault.MapView.SelectedMapId -ceq 'C01' -and $fault.MapView.Ready -and $fault.MapView.StatusLine -like 'C01:*loaded in*')
    $faultAuto.Checked=$true
    $faultClock=[Diagnostics.Stopwatch]::StartNew()
    while($true){
        [Windows.Forms.Application]::DoEvents()
        if($fault.MapView.StatusLine -like 'No 3D map selected:*AREA_MODEL_MANIFEST is missing*' -and $fault.MapBrowser.StatusText -like '*AREA_MODEL_MANIFEST is missing*'){break}
        if($faultClock.Elapsed.TotalSeconds -gt 15){break}
        Start-Sleep -Milliseconds 20
    }
    $faultMessage=$fault.MapView.StatusLine
    Assert "Auto-select in the manifest-free workspace explains the missing manifest instead of saying no match [status='$faultMessage']" ($null -eq $fault.MapView.SelectedMapId -and !$fault.MapView.Ready -and $null -eq $fault.MapView.LastError -and $faultMessage -like 'No 3D map selected:*AREA_MODEL_MANIFEST is missing*' -and $faultMessage.Contains('AREA_MODEL_MANIFEST is missing and could not be built automatically') -and $faultMessage.Contains('data\data\map') -and $faultMessage.Contains('"'+(Join-Path $tempWorkspace 'UNPACKED')+'"') -and $faultMessage.Contains('Expected manifest folder: "'+(Join-Path $tempWorkspace 'AREA_MODEL_MANIFEST')+'"') -and !$faultMessage.Contains('Get-DqixAreaModelManifest.ps1') -and $fault.MapBrowser.StatusText.Contains($faultMessage))
    Assert 'The manifest-free workspace map browser names the missing manifest link problem' ($fault.MapBrowser.CurrentAreaLinkProblem -like '*AREA_MODEL_MANIFEST is missing*' -and $fault.MapBrowser.CurrentAreaLinkProblem.Contains('could not be built automatically') -and !$fault.MapBrowser.CurrentAreaLinkProblem.Contains('Get-DqixAreaModelManifest.ps1'))
    Write-Host "INFO: manifest-free fault status: $faultMessage"
}finally{
    if($null -ne $fault){$fault.Close();$fault.Dispose()}
    $env:DQIX_AREA_MODEL_MANIFEST=$savedManifest
    if($realCodeDirectory){$library.ModelOptions.CodeDirectory=$realCodeDirectory}
    $library.ModelOptions.ConverterPath=$realConverterPath
}
# Prepared-workspace auto-build: the same C# step the preparation and startup services call.
$autoViewer=$null
try{
    $env:DQIX_AREA_MODEL_MANIFEST=$null
    $autoToken=[Threading.CancellationToken]::None
    $autoLog=[Collections.Generic.List[string]]::new()
    $autoAction=[Action[string]]{param($message) $autoLog.Add($message)}
    $autoFirst=[DqixAreaModelManifestBuilder]::Ensure($tempWorkspace,$null,$autoAction,$autoToken)
    $autoOut=$autoFirst.OutputDirectory
    $autoSecond=[DqixAreaModelManifestBuilder]::Ensure($tempWorkspace,$null,$autoAction,$autoToken)
    Assert 'Automatic builder writes the manifest into a prepared layout with no manifest' ($autoFirst.Built -and !$autoFirst.Reused -and !$autoFirst.Skipped -and $autoFirst.Areas -eq 4 -and $autoFirst.Supported -eq 4 -and $autoFirst.Blocked -eq 0 -and $autoOut -ieq (Join-Path $tempWorkspace 'AREA_MODEL_MANIFEST') -and (Test-Path -LiteralPath (Join-Path $autoOut 'dqix-area-model-manifest.json')) -and (Test-Path -LiteralPath (Join-Path $autoOut 'dqix-area-model-manifest-summary.json')) -and (Test-Path -LiteralPath (Join-Path $autoOut 'dqix-area-model-manifest-source.json')) -and !(Test-Path -LiteralPath (Join-Path $autoOut 'INCOMPLETE.txt')))
    Assert 'Automatic builder reuses the matching manifest without rebuilding' ($autoSecond.Reused -and !$autoSecond.Built -and $autoSecond.Areas -eq 4 -and $autoSecond.Message -like 'Reused existing area manifest*' -and @($autoLog|Where-Object {$_ -like 'Building area model manifest*'}).Count -eq 1)
    $autoF20=Get-Content -LiteralPath (Join-Path $autoOut 'areas\F20.json') -Raw|ConvertFrom-Json
    $autoBank=@($autoF20.Area.Banks|Where-Object {$_.Name -ceq 'F020M00T1'})[0]
    Assert 'Automatic manifest records the F20 alias visibly and supports F20' ($autoF20.Area.Supported -eq $true -and $autoBank.StoredName -ceq 'F20M00T1' -and $autoBank.Aliased -eq $true -and $autoBank.Stored -eq $true -and $autoBank.Signature -ceq 'BTX0')
    Write-Host ("INFO: automatic manifest on prepared layout: build {0:F1} ms, reuse {1:F1} ms; areas={2} supported={3} blocked={4}" -f $autoFirst.Milliseconds,$autoSecond.Milliseconds,$autoFirst.Areas,$autoFirst.Supported,$autoFirst.Blocked)
    $library.ModelOptions.Workspace=$tempWorkspace
    $library.ModelOptions.CacheDirectory='cache'
    $autoViewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections-auto-built'))
    $autoViewer.SuppressErrorDialogs=$true;$autoViewer.AttachMaps($startup.Maps)
    $autoViewer.Show();Pump {$autoViewer.PageReady}
    $autoViewer.NavigateTo('Maps')
    $autoSelect=$autoViewer.Controls.Find('AutoSelect3DMap',$true)[0]
    $autoViewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > F20M0001.obg')
    $autoClock=[Diagnostics.Stopwatch]::StartNew()
    while($autoViewer.MapBrowser.CurrentSource -cne 'data\pack_lv5\minimap.gp2 > F20M0001.obg' -or !$autoViewer.MapBrowser.PreviewReady){
        [Windows.Forms.Application]::DoEvents();[Threading.SynchronizationContext]::SetSynchronizationContext($uiSync);Start-Sleep -Milliseconds 15
        if($autoViewer.MapBrowser.LastError){throw "Auto-build preview failed: $($autoViewer.MapBrowser.LastError)"}
        if($autoClock.Elapsed.TotalSeconds -gt 90){throw 'Auto-build F20 preview timed out.'}
    }
    $autoSelect.Checked=$true;[Windows.Forms.Application]::DoEvents()
    $autoClock.Restart()
    while($true){
        [Windows.Forms.Application]::DoEvents();[Threading.SynchronizationContext]::SetSynchronizationContext($uiSync)
        if($autoViewer.MapView.CurrentMap -ceq 'F20' -and $autoViewer.MapView.Ready){break}
        if($autoViewer.MapView.Failed){throw "Auto-build F20 3D map failed: $($autoViewer.MapView.LastError)"}
        if($autoClock.Elapsed.TotalSeconds -gt 90){throw "Auto-build F20 3D map not ready: $($autoViewer.MapView.StatusLine)"}
        Start-Sleep -Milliseconds 15
    }
    Assert ("Auto-select loads F20 from the automatically built workspace manifest [status={0}]" -f $autoViewer.MapView.StatusLine) ($autoViewer.MapView.SelectedMapId -ceq 'F20' -and $autoViewer.MapView.CurrentMap -ceq 'F20' -and $autoViewer.MapView.Ready -and $autoViewer.MapView.StatusLine -like 'F20:*' -and $autoViewer.MapBrowser.StatusText -like '*3D map selected: F20 (first supported linked 3D area).*')
    Write-Host "INFO: auto-built workspace manifest loaded F20: $($autoViewer.MapView.StatusLine)"
}finally{
    if($null -ne $autoViewer){$autoViewer.Close();$autoViewer.Dispose()}
    $env:DQIX_AREA_MODEL_MANIFEST=$savedManifest
}
foreach($path in $protected.Keys){Assert "Protected source unchanged: $([IO.Path]::GetFileName($path))" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ceq $protected[$path])}
Write-Host "INFO: startup $startupMs ms; $checks map-area auto-select real-data checks passed. Artifacts: $run"
