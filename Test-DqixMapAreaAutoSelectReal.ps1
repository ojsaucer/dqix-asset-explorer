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
$mapFiles=@('C01.ambl','C01.amdj','C01M03.ambl','C01M03.amdj','C01M04.ambl','C01M04.amdj','C01M05.ambl','C01M05.amdj','C01M06.ambl','C01M06.amdj','C01M07.ambl','C01M07.amdj','C01M08.ambl','C01M08.amdj','C01M09.ambl','C01M09.amdj','C01M10.ambl','C01M10.amdj','C01M12.ambl','C01M12.amdj','C01M14.ambl','C01M14.amdj','O00.ambl','O00a.amdj','O00b.amdj','F20.ambl','F20.amdj','D17M04.ambl','D17M04.amdj','F21.ambl','F21.amdj','B01M05.ambl','B01M05.amdj')
foreach($file in $mapFiles){Copy-Item -LiteralPath (Join-Path $realMapFolder $file) -Destination (Join-Path $tempMap $file)}
$minimapSource=Join-Path $mapRoot 'UNPACKED\data\data\pack_lv5\minimap.gp2'
$tempPack=Join-Path $tempWorkspace 'UNPACKED\data\data\pack_lv5'
[void][IO.Directory]::CreateDirectory($tempPack)
Copy-Item -LiteralPath $minimapSource -Destination (Join-Path $tempPack 'minimap.gp2')
$realObgFolder=Join-Path $mapRoot 'TEXTURE_EXPORT\assets\a006423\export'
$tempObgFolder=Join-Path $tempWorkspace 'TEXTURE_EXPORT\assets\a006423\export'
[void][IO.Directory]::CreateDirectory($tempObgFolder)
$obgFiles=@('C01M0001.obg','O00M0001.obg','F20M0001.obg','C01M1401.obg','D17M0401.obg','F21M0001.obg','name0.obg')
foreach($file in $obgFiles){Copy-Item -LiteralPath (Join-Path $realObgFolder $file) -Destination (Join-Path $tempObgFolder $file)}
$library=$startup.Library;$library.ModelOptions.Workspace=$tempWorkspace;$library.ModelOptions.CacheDirectory='cache'
$protected=[ordered]@{}
foreach($file in @('dqix-area-model-manifest-summary.json','areas\C01.json','areas\C01M14.json','areas\O00a.json','areas\O00b.json','areas\F20.json','areas\D17M04.json','areas\F21.json','areas\B01M05.json')){
    $path=Join-Path $ManifestRoot $file
    if(Test-Path -LiteralPath $path -PathType Leaf){$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
foreach($file in $mapFiles){
    $path=Join-Path $realMapFolder $file
    $protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
$protected[$minimapSource]=(Get-FileHash -LiteralPath $minimapSource -Algorithm SHA256).Hash
foreach($file in $obgFiles){
    $path=Join-Path $realObgFolder $file
    $protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
$viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
$viewer.SuppressErrorDialogs=$true;$viewer.AttachMaps($startup.Maps)
try{
    $viewer.Show();Pump {$viewer.PageReady}
    $viewer.NavigateTo('Maps')
    $auto=Control 'AutoSelect3DMap'
    Assert 'Auto-select 3D map option is present and off by default' ($null -ne $auto -and $auto -is [Windows.Forms.CheckBox] -and !$auto.Checked -and !$viewer.MapBrowser.AutoSelect3DMap)
    Assert 'The 3D map list initially lists every map in the workspace' ($viewer.MapView.TotalMapCount -eq 17 -and $viewer.MapView.MapCount -eq 17 -and $viewer.MapView.HasMap('B01M05'))
    Assert 'A 3D area with no 2D minimap link still loads manually in the 3D viewer' ($viewer.MapView.SelectMap('B01M05'))
    Wait-MapView 'B01M05'
    Assert 'The unlinked 3D area B01M05 is drawn without a 2D map' ($viewer.MapView.SelectedMapId -ceq 'B01M05' -and $viewer.MapView.CurrentMap -ceq 'B01M05' -and $viewer.MapView.Ready -and $null -eq $viewer.MapView.LastError)

    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M0001.obg'
    [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 100;[Windows.Forms.Application]::DoEvents()
    $c01Areas='C01,C01M03,C01M04,C01M05,C01M06,C01M07,C01M08,C01M09,C01M10,C01M12'
    Assert 'With the option off a 2D selection filters the 3D selector but does not select a 3D map' ($viewer.MapBrowser.CurrentAreaLink -ceq $c01Areas -and $viewer.MapView.MapCount -eq 10 -and (($viewer.MapView.ListedMaps -join ',') -ceq $c01Areas) -and $null -eq $viewer.MapView.SelectedMapId -and $viewer.MapView.CurrentMap -ceq 'B01M05' -and $viewer.MapBrowser.StatusText -notlike '*3D map selected*' -and $viewer.MapBrowser.StatusText -like '*Multiple area variants: choose C01,C01M03*')
    Assert 'With the option off a linked 3D map can still be chosen from the filtered selector' ($viewer.MapView.SelectMap('C01M03'))
    Wait-MapView 'C01M03'
    Assert 'The chosen linked 3D map C01M03 is drawn' ($viewer.MapView.SelectedMapId -ceq 'C01M03' -and $viewer.MapView.CurrentMap -ceq 'C01M03' -and $viewer.MapView.Ready)
    $auto.Checked=$true;[Windows.Forms.Application]::DoEvents()
    $c01Choice='Multiple linked 3D maps: choose one in the map list: C01, C01M03, C01M04, C01M05, C01M06, C01M07, C01M08, C01M09, C01M10, C01M12.'
    Pump {$viewer.MapView.StatusLine -ceq $c01Choice -or $viewer.MapView.LastError}
    Assert 'Turning auto-select on with ten linked 3D maps keeps only those matches and asks for a choice' ($viewer.MapView.MapCount -eq 10 -and (($viewer.MapView.ListedMaps -join ',') -ceq $c01Areas) -and $null -eq $viewer.MapView.SelectedMapId -and !$viewer.MapView.Ready -and $null -eq $viewer.MapView.LastError -and $viewer.MapView.StatusLine -ceq $c01Choice -and $viewer.MapBrowser.StatusText.Contains($c01Choice))
    Assert 'Choosing one linked 3D map from the filtered selector draws it' ($viewer.MapView.SelectMap('C01M12'))
    Wait-MapView 'C01M12'
    Assert 'The chosen linked 3D map C01M12 is drawn' ($viewer.MapView.SelectedMapId -ceq 'C01M12' -and $viewer.MapView.CurrentMap -ceq 'C01M12' -and $viewer.MapView.Ready)

    $clock=[Diagnostics.Stopwatch]::StartNew()
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M1401.obg'
    $singleTwoD=$clock.ElapsedMilliseconds
    $clock.Restart();Wait-MapView 'C01M14';$singleThreeD=$clock.ElapsedMilliseconds
    Assert ("A 2D map with one linked 3D area keeps auto-select [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$viewer.MapView.StatusLine) ($viewer.MapView.SelectedMapId -ceq 'C01M14' -and $viewer.MapView.CurrentMap -ceq 'C01M14' -and $viewer.MapView.Ready -and $viewer.MapView.MapCount -eq 1 -and (($viewer.MapView.ListedMaps -join ',') -ceq 'C01M14') -and $viewer.MapBrowser.CurrentAreaLink -ceq 'C01M14' -and $viewer.MapBrowser.StatusText -like '*Matching zone group: C01M1400 in C01M14.*' -and $viewer.MapBrowser.StatusText -like '*3D map selected: C01M14 (first supported linked 3D area).*')
    Write-Host "INFO: auto-select C01M14: 2D preview $singleTwoD ms, 3D map ready $singleThreeD ms, combined $($singleTwoD+$singleThreeD) ms"

    Select-Preview 'data\pack_lv5\minimap.gp2 > O00M0001.obg'
    $o00Choice='Multiple linked 3D maps: choose one in the map list: O00a, O00b.'
    Pump {$viewer.MapView.StatusLine -ceq $o00Choice -or $viewer.MapView.LastError}
    Assert 'The shared world-map 2D source shows only O00a and O00b in the selector' ($viewer.MapView.MapCount -eq 2 -and (($viewer.MapView.ListedMaps -join ',') -ceq 'O00a,O00b') -and $null -eq $viewer.MapView.SelectedMapId -and !$viewer.MapView.Ready -and $null -eq $viewer.MapView.LastError -and $viewer.MapView.StatusLine -ceq $o00Choice -and $viewer.MapBrowser.StatusText -like '*Multiple area variants: choose O00a,O00b.*' -and $viewer.MapBrowser.StatusText.Contains($o00Choice))
    Assert 'Choosing O00b from the world-map selector draws O00b' ($viewer.MapView.SelectMap('O00b'))
    Wait-MapView 'O00b'
    Assert 'The chosen world-map variant O00b is drawn' ($viewer.MapView.SelectedMapId -ceq 'O00b' -and $viewer.MapView.CurrentMap -ceq 'O00b' -and $viewer.MapView.Ready)

    $clock.Restart()
    Select-Preview 'data\pack_lv5\minimap.gp2 > F20M0001.obg'
    $f20TwoD=$clock.ElapsedMilliseconds
    $clock.Restart();Wait-MapView 'F20';$f20ThreeD=$clock.ElapsedMilliseconds
    $f20Status=$viewer.MapView.StatusLine
    Assert ("Auto-select loads F20 through the recorded F020M00T1 -> F20M00T1 bank alias [sel={0} cur={1} ready={2} status={3}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$f20Status) ($viewer.MapView.SelectedMapId -ceq 'F20' -and $viewer.MapView.CurrentMap -ceq 'F20' -and $viewer.MapView.Ready -and $f20Status -like 'F20:*' -and (($viewer.MapView.ListedMaps -join ',') -ceq 'F20') -and $viewer.MapBrowser.StatusText -like '*3D map selected: F20 (first supported linked 3D area).*' -and $viewer.MapBrowser.StatusText -like '*Other linked 3D areas: F49, H14.*' -and $viewer.MapBrowser.StatusText -notlike '*3D blocked*' -and $null -eq $viewer.MapView.LastError)
    Write-Host "INFO: auto-select F20: 2D preview $f20TwoD ms, 3D map ready $f20ThreeD ms, combined $($f20TwoD+$f20ThreeD) ms; status='$f20Status'"

    Select-Preview 'data\pack_lv5\minimap.gp2 > D17M0401.obg'
    $d17Message='No 3D map selected: D17M04 (3D blocked: Missing BMBL shared texture bank: D1704T1).'
    Pump {$viewer.MapView.StatusLine -ceq $d17Message -or $viewer.MapView.LastError}
    Assert "Blocked 2D map D17M0401 lists only D17M04 and explains the blocker [status='$($viewer.MapView.StatusLine)']" ($viewer.MapView.MapCount -eq 1 -and (($viewer.MapView.ListedMaps -join ',') -ceq 'D17M04') -and $viewer.MapBrowser.CurrentAreaLink -ceq 'D17M04' -and $null -eq $viewer.MapView.SelectedMapId -and !$viewer.MapView.Ready -and $null -eq $viewer.MapView.LastError -and $viewer.MapView.StatusLine -ceq $d17Message -and $viewer.MapBrowser.StatusText.Contains($d17Message))

    Select-Preview 'data\pack_lv5\minimap.gp2 > F21M0001.obg'
    $f21Message='No 3D map selected: F21 (3D blocked: Missing BMBL shared texture bank: F201M00T1).'
    Pump {$viewer.MapView.StatusLine -ceq $f21Message -or $viewer.MapView.LastError}
    Assert "Blocked 2D map F21M0001 lists only F21 and explains the blocker [status='$($viewer.MapView.StatusLine)']" ($viewer.MapView.MapCount -eq 1 -and (($viewer.MapView.ListedMaps -join ',') -ceq 'F21') -and $viewer.MapBrowser.CurrentAreaLink -ceq 'F21' -and $null -eq $viewer.MapView.SelectedMapId -and !$viewer.MapView.Ready -and $null -eq $viewer.MapView.LastError -and $viewer.MapView.StatusLine -ceq $f21Message -and $viewer.MapBrowser.StatusText.Contains($f21Message))

    Select-Preview 'data\pack_lv5\minimap.gp2 > name0.obg'
    Pump {$viewer.MapView.StatusLine -ceq 'No matching 3D map area for this 2D map.' -and $viewer.MapBrowser.StatusText -like '*No matching 3D map area.*'}
    Assert ("UI-only minimap under auto-select shows no matching area and an empty 3D list without an error [sel={0} cur={1} ready={2} status='{3}' mb='{4}' err={5}]" -f $viewer.MapView.SelectedMapId,$viewer.MapView.CurrentMap,$viewer.MapView.Ready,$viewer.MapView.StatusLine,$viewer.MapBrowser.StatusText,$viewer.MapView.LastError) ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapView.MapCount -eq 0 -and $viewer.MapView.StatusLine -ceq 'No matching 3D map area for this 2D map.' -and $viewer.MapBrowser.StatusText -like '*No matching 3D map area.*' -and $null -eq $viewer.MapView.LastError)
    $auto.Checked=$false;[Windows.Forms.Application]::DoEvents()
    $autoPrefs=[DqixViewerPreferences]::new((Join-Path $run 'preferences'))
    Assert 'Turning auto-select off is persisted with the view preferences' (!$autoPrefs.MapAreaAutoSelect -and !$autoPrefs.Dark -and !$autoPrefs.LastError)
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M0001.obg'
    [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 100;[Windows.Forms.Application]::DoEvents()
    Assert 'With the option off a 2D selection filters the list and leaves the 3D map unchanged' ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapView.MapCount -eq 10 -and (($viewer.MapView.ListedMaps -join ',') -ceq $c01Areas) -and $viewer.MapBrowser.StatusText -notlike '*3D map selected*')
    Select-Preview 'data\pack_lv5\minimap.gp2 > C01M1401.obg'
    [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 100;[Windows.Forms.Application]::DoEvents()
    Assert 'With the option off a single-match 2D selection filters the list without auto-loading' ($null -eq $viewer.MapView.SelectedMapId -and $viewer.MapView.MapCount -eq 1 -and (($viewer.MapView.ListedMaps -join ',') -ceq 'C01M14') -and $viewer.MapBrowser.StatusText -notlike '*3D map selected*')
    Assert 'With the option off the filtered single match can still be chosen manually' ($viewer.MapView.SelectMap('C01M14'))
    Wait-MapView 'C01M14'
    Assert 'The manually chosen C01M14 is drawn with auto-select off' ($viewer.MapView.SelectedMapId -ceq 'C01M14' -and $viewer.MapView.CurrentMap -ceq 'C01M14' -and $viewer.MapView.Ready)
    $auto.Checked=$true;[Windows.Forms.Application]::DoEvents()
    Pump {$viewer.MapBrowser.StatusText -like '*3D map selected: C01M14 (first supported linked 3D area).*' -or $viewer.MapView.LastError}
    $autoPrefs=[DqixViewerPreferences]::new((Join-Path $run 'preferences'))
    Assert 'Turning auto-select on activates the current single-match link and is persisted' ($viewer.MapView.SelectedMapId -ceq 'C01M14' -and $viewer.MapView.Ready -and $autoPrefs.MapAreaAutoSelect -and !$autoPrefs.Dark)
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
    Assert 'Automatic builder writes the manifest into a prepared layout with no manifest' ($autoFirst.Built -and !$autoFirst.Reused -and !$autoFirst.Skipped -and $autoFirst.Areas -eq 17 -and $autoFirst.Supported -eq 15 -and $autoFirst.Blocked -eq 2 -and $autoOut -ieq (Join-Path $tempWorkspace 'AREA_MODEL_MANIFEST') -and (Test-Path -LiteralPath (Join-Path $autoOut 'dqix-area-model-manifest.json')) -and (Test-Path -LiteralPath (Join-Path $autoOut 'dqix-area-model-manifest-summary.json')) -and (Test-Path -LiteralPath (Join-Path $autoOut 'dqix-area-model-manifest-source.json')) -and !(Test-Path -LiteralPath (Join-Path $autoOut 'INCOMPLETE.txt')))
    Assert 'Automatic builder reuses the matching manifest without rebuilding' ($autoSecond.Reused -and !$autoSecond.Built -and $autoSecond.Areas -eq 17 -and $autoSecond.Message -like 'Reused existing area manifest*' -and @($autoLog|Where-Object {$_ -like 'Building area model manifest*'}).Count -eq 1)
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
