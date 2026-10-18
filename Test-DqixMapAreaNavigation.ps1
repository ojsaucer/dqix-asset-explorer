[CmdletBinding()]
param([string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh Windows PowerShell -STA process.'}
if(!$CheckpointPath){$CheckpointPath=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
$run=Join-Path $PSScriptRoot ('TEST_MAP_AREA_NAVIGATION.work\'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Assert([string]$Name,[bool]$Pass){if(!$Pass){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Pump([scriptblock]$Ready){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while(!(& $Ready)){
        [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15
        if($clock.Elapsed.TotalSeconds -gt 90){throw 'Map-to-area navigation timed out.'}
    }
}
function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
function CurrentMap(){return $viewer.MapBrowser.GetType().GetField('current',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer.MapBrowser)}
$protected=[ordered]@{}
foreach($file in @('UNPACKED\data\data\map\C01.amdj','UNPACKED\data\data\map\C01.ambl',
    'UNPACKED\data\data\map\O00.ambl','UNPACKED\data\data\map\O00b.amdj',
    'UNPACKED\data\data\map\F20.ambl','UNPACKED\data\data\map\F20.amdj',
    'AREA_MODEL_MANIFEST\dqix-area-model-manifest-summary.json','AREA_MODEL_MANIFEST\areas\C01.json',
    'AREA_MODEL_MANIFEST\areas\O00b.json','AREA_MODEL_MANIFEST\areas\F20.json')){
    $path=Join-Path $PSScriptRoot $file;$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$library=$startup.Library;$library.ModelOptions.CacheDirectory=Join-Path $run 'model-cache'
$uiOnly=@('barhp','barmp','marker0','marker1','marker2','marker3','marker4','minimapbg','minimapbg2','minimapbg3','minimapbg4',
    'name0','name00','name00my','pd_ab_kari','pd_ab_main01','pd_ab_title','T00MAP01','T99MAP01','Z01','Z02','Z03','Z04','Z05')
$coverage=[Collections.Generic.List[object]]::new()
foreach($row in $startup.Maps){
    $name=[DqixViewerLibrary]::Field($row,'Name')
    $source=[DqixViewerLibrary]::Field($row,'Source')
    $hash=[DqixViewerLibrary]::Field($row,'SourceSHA256')
    $link=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$null,$source,$hash,[Threading.CancellationToken]::None)
    $status=if($uiOnly -ccontains $name){'ui-only'}elseif($null -eq $link){'missing'}elseif(@($link.Targets|Where-Object {!$_.Supported}).Count -gt 0){'blocked-3d'}elseif($link.Targets.Count -gt 1){'choose-variant'}else{'3d-preview'}
    $coverage.Add([ordered]@{Source=$source;SHA256=$hash;Status=$status;Targets=$(if($link){@($link.Targets|ForEach-Object {[ordered]@{Area=$_.Area;Group=$_.Group;Supported=$_.Supported;Blocker=$_.Blocker}})}else{@()})})
}
$coveragePath=Join-Path $run 'map-area-coverage.json'
[IO.File]::WriteAllText($coveragePath,([ordered]@{Basis='Verified OBG source identity plus exact BMBL zone group, with pinned retail exceptions; never visual similarity';Rows=@($coverage)}|ConvertTo-Json -Depth 7),[Text.Encoding]::UTF8)
$statuses=@{};foreach($entry in $coverage){if(!$statuses.ContainsKey($entry.Status)){$statuses[$entry.Status]=0};$statuses[$entry.Status]++}
Assert 'Coverage separates all 268 OBG sources into location maps and UI graphics' ($coverage.Count -eq 268 -and $statuses['ui-only'] -eq 24 -and !$statuses.ContainsKey('missing'))
Assert 'Every location map has a link, choice or explicit 3D blocker' ($statuses['3d-preview'] -eq 239 -and $statuses['choose-variant'] -eq 2 -and $statuses['blocked-3d'] -eq 3)
$viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
$viewer.SuppressErrorDialogs=$true;$viewer.AttachMaps($startup.Maps)
try{
    $viewer.Show();Pump {$viewer.PageReady}
    $viewer.NavigateTo('Maps')
    $source='data\pack_lv5\minimap.gp2 > C01M0001.obg'
    $viewer.MapBrowser.SelectSource($source);Pump {$viewer.MapBrowser.PreviewReady}
    $map=CurrentMap
    $protected[$map.Path]=(Get-FileHash -LiteralPath $map.Path -Algorithm SHA256).Hash
    Assert 'Stornway minimap source is the pinned OBG member' ($viewer.MapBrowser.CurrentSource -ceq $source -and $map.Hash -ceq '4d0d298fb614ad201cdf422c936e167b4824cf51a2f65154cfe59953ca9a8cfd')
    Assert 'Maps enables the C01 jump only for the unique supported zone group' ($viewer.MapBrowser.CurrentAreaLink -ceq 'C01' -and (Control 'OpenMapArea').Enabled)
    $original=$map.Path
    try{
        $map.Path=Join-Path $run 'absent.obg'
        (Control 'OpenMapArea').PerformClick()
        Pump {$viewer.MapBrowser.StatusText -like '3D area unavailable:*'}
        Assert 'Changed minimap source cannot open an area' (@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'}).Count -eq 0 -and $viewer.MapBrowser.StatusText -match 'OBG map changed|Could not find')
    }finally{$map.Path=$original}
    (Control 'OpenMapArea').PerformClick()
    Pump {@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'}).Count -eq 1}
    $area=@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'})[0]
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($area.Controls.Find('AreaName',$true)[0].SelectedItem -cne 'C01'){
        [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15
        if($clock.Elapsed.TotalSeconds -gt 20){
            $selector=$area.Controls.Find('AreaName',$true)[0]
            throw "Area window did not select C01: selected=$($selector.SelectedItem); items=$($selector.Items.Count); status=$($area.StatusText); mapStatus=$($viewer.MapBrowser.StatusText); shown=$($area.Visible); closing=$($area.IsDisposed)"
        }
    }
    Assert 'Maps opens the area browser directly on C01' ($area.Controls.Find('AreaName',$true)[0].SelectedItem -ceq 'C01' -and $viewer.ActiveSection -ceq 'Maps')
    $area.Close();$area.Dispose()
    $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > O00M0001.obg');Pump {$viewer.MapBrowser.PreviewReady}
    Assert 'World map offers both explicit shared-AMBL variants' ($viewer.MapBrowser.CurrentAreaLink -ceq 'O00a,O00b' -and (Control 'OpenMapArea').Enabled -and (Control 'OpenMapArea').Text -like 'Choose*')
    (Control 'OpenMapArea').PerformClick()
    Pump {@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'MapAreaChoice'}).Count -eq 1}
    $choice=@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'MapAreaChoice'})[0]
    Assert 'Multiple area variants require an explicit selection' ($choice.Controls.Find('MapAreaTargets',$true)[0].Items.Count -eq 2 -and !$choice.Controls.Find('ChooseMapArea',$true)[0].Enabled)
    $choice.Controls.Find('MapAreaTargets',$true)[0].SelectedIndex=1
    $choice.Controls.Find('ChooseMapArea',$true)[0].PerformClick()
    Pump {@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'}).Count -eq 1}
    $world=@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'})[0]
    Pump {$world.Controls.Find('AreaName',$true)[0].SelectedItem -ceq 'O00b'}
    Assert 'Explicit world-map choice opens O00b, not a guessed default' ($world.Controls.Find('AreaName',$true)[0].SelectedItem -ceq 'O00b')
    $world.Close();$world.Dispose()
    $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > F20M0001.obg');Pump {$viewer.MapBrowser.PreviewReady -and $viewer.MapBrowser.StatusText -like 'Preview only*'}
    Assert 'Blocked F20 map offers evidence, not a 3D preview claim' ($viewer.MapBrowser.CurrentAreaLink -ceq 'F20' -and (Control 'OpenMapArea').Text -like 'View area evidence*' -and $viewer.MapBrowser.StatusText -like '*Missing BMBL shared texture bank*')
    (Control 'OpenMapArea').PerformClick()
    $wait=[Diagnostics.Stopwatch]::StartNew()
    while(@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaAssociations'}).Count -ne 1){
        [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15
        if($wait.Elapsed.TotalSeconds -gt 20){throw "Blocked F20 evidence window unavailable: $($viewer.MapBrowser.StatusText); forms=$(@([Windows.Forms.Application]::OpenForms|ForEach-Object {$_.Name}) -join ',')"}
    }
    $evidence=@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaAssociations'})[0]
    Pump {$evidence.Controls.Find('AssociationArea',$true)[0].SelectedItem -ceq 'F20'}
    Assert 'Blocked F20 route opens its source evidence without rendering an unsupported scene' (@([Windows.Forms.Application]::OpenForms|Where-Object {$_.Name -ceq 'AreaBrowser'}).Count -eq 0 -and $evidence.Controls.Find('AssociationArea',$true)[0].SelectedItem -ceq 'F20')
    $evidence.Close();$evidence.Dispose()
    $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > name0.obg');Pump {$viewer.MapBrowser.PreviewReady}
    Assert 'UI-only minimap image keeps the 3D jump disabled' ($viewer.MapBrowser.CurrentAreaLink -ceq '' -and !(Control 'OpenMapArea').Enabled)
}finally{$viewer.Close();$viewer.Dispose()}
foreach($path in $protected.Keys){Assert "Protected source unchanged: $([IO.Path]::GetFileName($path))" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ceq $protected[$path])}
Write-Host "PASS: $checks map-to-area checks. Artifacts: $run"
