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
    'AREA_MODEL_MANIFEST\dqix-area-model-manifest-summary.json','AREA_MODEL_MANIFEST\areas\C01.json')){
    $path=Join-Path $PSScriptRoot $file;$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$library=$startup.Library;$library.ModelOptions.CacheDirectory=Join-Path $run 'model-cache'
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
    Assert 'Unpaired O00 minimap keeps the 3D jump disabled' ($viewer.MapBrowser.CurrentAreaLink -ceq '' -and !(Control 'OpenMapArea').Enabled)
    $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > name0.obg');Pump {$viewer.MapBrowser.PreviewReady}
    Assert 'UI-only minimap image keeps the 3D jump disabled' ($viewer.MapBrowser.CurrentAreaLink -ceq '' -and !(Control 'OpenMapArea').Enabled)
}finally{$viewer.Close();$viewer.Dispose()}
foreach($path in $protected.Keys){Assert "Protected source unchanged: $([IO.Path]::GetFileName($path))" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ceq $protected[$path])}
Write-Host "PASS: $checks map-to-area checks. Artifacts: $run"
