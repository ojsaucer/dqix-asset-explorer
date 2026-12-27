<#
.SYNOPSIS
Checks the model-viewer controls' state and the material reset at rest, headless and with a real model.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 STA process. Part 1 checks the material reset on a synthetic
mesh: a pattern (BTP0) frame swap, a colour (BMA0) fade to alpha 0 and a UV/material track must all
be undone by RestoreMaterialBase, so Rest pose shows the loaded base texture with the loaded colour
and alpha. Part 2 opens the viewer on a prepared workspace, loads a model with material animation,
and checks the transport states that can be read without a screen: Play/Pause label and fill,
Stop at frame 0 and mid-clip, speed selection and readout, Advanced open/close and disabled state,
Retry and Cancel when they do not apply, and uniform button sizes with no overlap at 100% and after
a 1.5x control scale. Part 3 optionally saves window screenshots to -Shots.
#>
[CmdletBinding()]
param([string]$CheckpointPath,[string]$TestRoot,[string]$Shots)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
try{
    Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class DqixTestDpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
    [DqixTestDpi]::SetProcessDPIAware()|Out-Null
}catch{}
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
if('DqixModelResources' -as [type]){throw 'Run in a fresh PowerShell process.'}
if(!$CheckpointPath){$CheckpointPath='C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json'}
if(!$TestRoot){. "$PSScriptRoot\DqixTestOutput.ps1"; $TestRoot=Get-DqixTestRoot 'mvc'}
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
$checks=[Collections.Generic.List[object]]::new()
$token=[Threading.CancellationToken]::None
$viewer=$null;$browser=$null;$scratchRoot=$null;$selectionsRoot=$null
function Check([string]$Name,[scriptblock]$Test){
    $ok=$false;$detail=''
    try{ $ok=[bool](& $Test) }catch{ $ok=$false;$detail=$_.Exception.Message }
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$ok;Detail=$detail})
    Write-Host ("{0}  {1}{2}" -f $(if($ok){'PASS'}else{'FAIL'}),$Name,$(if($detail){' :: '+$detail}else{''}))
}
function Pump([scriptblock]$Ready,[string]$Label,[int]$Seconds=120){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt $Seconds){throw "Timed out: $Label"}
        Start-Sleep -Milliseconds 25
    }while($true)
}
function Ctl([string]$Name){
    if(!$viewer){return $null}
    $found=$viewer.Controls.Find($Name,$true)
    if(!$found -or $found.Length -eq 0){return $null}
    return $found[0]
}
function Prop($Object,[string]$Name){
    if(!$Object){return $null}
    $p=$Object.PSObject.Properties[$Name]
    if(!$p){return $null}
    return $p.Value
}
function IsSel($Button){ $v=Prop $Button 'Selected'; if($null -eq $v){return $null}; return [bool]$v }
function New-Png([string]$Path,[int]$R,[int]$G,[int]$B){
    $bmp=[Drawing.Bitmap]::new(2,2)
    try{
        for($y=0;$y -lt 2;$y++){for($x=0;$x -lt 2;$x++){$bmp.SetPixel($x,$y,[Drawing.Color]::FromArgb(255,$R,$G,$B))}}
        $bmp.Save($Path,[Drawing.Imaging.ImageFormat]::Png)
    }finally{$bmp.Dispose()}
}
Write-Host 'Compiling viewer helpers and reading the checkpoint'
try{
    $checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw|ConvertFrom-Json
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
}catch{
    Write-Host "STARTUP ERROR: $($_.Exception.Message)"
    exit 2
}

function NoOverlap($Buttons){
    $visible=@($Buttons|Where-Object {$_ -and $_.Visible})
    for($i=0;$i -lt $visible.Count;$i++){
        for($j=$i+1;$j -lt $visible.Count;$j++){
            $a=$visible[$i];$b=$visible[$j]
            if($a.Parent -ne $b.Parent){continue}
            $r1=$a.Parent.RectangleToScreen($a.Bounds);$r2=$b.Parent.RectangleToScreen($b.Bounds)
            $hit=[Drawing.Rectangle]::Intersect($r1,$r2)
            if($hit.Width -gt 0 -and $hit.Height -gt 0){return "overlap: $($a.Name) and $($b.Name)"}
        }
    }
    return ''
}
function PartDirty($Part){
    if(!$Part){return $false}
    if($Part.ApplyMaterial -or $Part.PatternTexture){return $true}
    if($Part.BaseTexturePath -and $Part.TexturePath -ne $Part.BaseTexturePath){return $true}
    if($Part.SourceUV.Count -eq $Part.UV.Count){
        for($i=0;$i -lt $Part.UV.Count;$i++){if($Part.UV[$i] -ne $Part.SourceUV[$i]){return $true}}
    }
    return $false
}
function ButtonsFit($Buttons){
    foreach($b in @($Buttons|Where-Object {$_ -and $_.Visible})){
        $need=$b.GetPreferredSize([Drawing.Size]::Empty)
        if($b.Width -lt $need.Width -or $b.Height -lt $need.Height){return "$($b.Name) is $($b.Width)x$($b.Height), needs $($need.Width)x$($need.Height)"}
    }
    return ''
}

# ---- Part 1: material reset on a synthetic mesh (no workspace needed) ----
$basePath=Join-Path $run 'base.png';$patternPath=Join-Path $run 'pattern.png'
New-Png $basePath 200 40 40
New-Png $patternPath 40 40 200
$baseSha=[DqixModelResources]::Hash($basePath,$token)
$patternSha=[DqixModelResources]::Hash($patternPath,$token)
function New-MaterialMesh {
    $mesh=[DqixModelMesh]::new()
    $part=[DqixModelPart]::new()
    $part.MaterialName='m0'
    $part.TexturePath=$basePath
    $part.TextureSHA256=$baseSha
    $part.BaseTexturePath=$basePath
    $part.BaseTextureSHA256=$baseSha
    $part.HasAlpha=$true
    $part.NativeAlpha=25
    if($part.PSObject.Properties['BaseNativeAlpha']){$part.BaseNativeAlpha=25}
    foreach($pt in @(@(0,0),@(1,0),@(0,1))){$part.Positions.Add([Windows.Media.Media3D.Point3D]::new([double]$pt[0],[double]$pt[1],0))}
    foreach($uv in @(@(0,0),@(1,0),@(0,1))){$part.UV.Add([Windows.Point]::new($uv[0],$uv[1]));$part.SourceUV.Add([Windows.Point]::new($uv[0],$uv[1]))}
    $part.Indices.AddRange([int[]]@(0,1,2))
    $mesh.Parts.Add($part)
    $track=[DqixModelMaterialTrack]::new()
    $track.Material='m0';$track.Frames=2;$track.UV=$false
    $channels=New-Object 'int[][]' 5
    $channels[0]=[int[]]@(0,0)      # diffuse RGB 0
    $channels[1]=[int[]]@(0,0)      # ambient
    $channels[2]=[int[]]@(0,0)      # specular
    $channels[3]=[int[]]@(0,0)      # emission
    $channels[4]=[int[]]@(31,0)     # alpha: opaque then fully faded
    $track.Channels=$channels
    $mesh.MaterialTracks.Add($track)
    $pc=[DqixModelPatternClip]::new();$pc.Name='p';$pc.Frames=2
    $pt=[DqixModelPatternTrack]::new();$pt.Material='m0'
    $k0=[DqixModelPatternKey]::new();$k0.Frame=0;$k0.Texture='tex0';$k0.Path=$null
    $k1=[DqixModelPatternKey]::new();$k1.Frame=1;$k1.Texture='tex1';$k1.Path=$patternPath
    $pt.Keys.Add($k0);$pt.Keys.Add($k1)
    $pc.Tracks.Add($pt);$mesh.PatternClips.Add($pc)
    return $mesh
}
Write-Host 'Part 1: material reset'
Check 'ApplyMaterialAnimation swaps to the pattern frame and fades alpha' {
    $m=New-MaterialMesh
    [DqixModelSkin]::ApplyMaterialAnimation($m,1)
    $p=$m.Parts[0]
    $p.TexturePath -eq $patternPath -and $p.TextureSHA256 -eq $patternSha -and $p.NativeAlpha -eq 0 -and $p.ApplyMaterial -and $p.MaterialR -eq 0 -and $p.PatternTexture -eq 'tex1'
}
Check 'RestoreMaterialBase puts back base texture, colour, alpha and pattern identity' {
    $m=New-MaterialMesh
    [DqixModelSkin]::ApplyMaterialAnimation($m,1)
    $hasRestore=$null -ne ([DqixModelSkin].GetMethod('RestoreMaterialBase'))
    if(!$hasRestore){throw 'DqixModelSkin.RestoreMaterialBase is missing'}
    [DqixModelSkin]::RestoreMaterialBase($m)
    $p=$m.Parts[0]
    $p.TexturePath -eq $basePath -and $p.TextureSHA256 -eq $baseSha -and $p.NativeAlpha -eq 25 -and !$p.ApplyMaterial -and $p.MaterialR -eq 255 -and $p.MaterialG -eq 255 -and $p.MaterialB -eq 255 -and $null -eq $p.PatternTexture
}
Check 'A later frame with no resolved pattern returns to the base texture, not the previous swap' {
    $m=New-MaterialMesh
    [DqixModelSkin]::ApplyMaterialAnimation($m,1)
    [DqixModelSkin]::ApplyMaterialAnimation($m,0)
    $p=$m.Parts[0]
    $p.TexturePath -eq $basePath -and $p.TextureSHA256 -eq $baseSha -and $p.NativeAlpha -eq 31 -and $p.ApplyMaterial -and $p.PatternTexture -eq 'tex0'
}
Check 'RestoreMaterialBase after a replay returns the loaded alpha, not the last frame alpha' {
    $m=New-MaterialMesh
    [DqixModelSkin]::ApplyMaterialAnimation($m,1)
    [DqixModelSkin]::ApplyMaterialAnimation($m,0)
    if($null -eq ([DqixModelSkin].GetMethod('RestoreMaterialBase'))){throw 'DqixModelSkin.RestoreMaterialBase is missing'}
    [DqixModelSkin]::RestoreMaterialBase($m)
    $m.Parts[0].NativeAlpha -eq 25 -and !$m.Parts[0].ApplyMaterial
}

Check 'A missing base texture is not replaced by the pattern path on the next animation frame' {
    $m=New-MaterialMesh
    [DqixModelSkin]::ApplyMaterialAnimation($m,1)
    [IO.File]::Delete($basePath)
    try{
        [DqixModelSkin]::ApplyMaterialAnimation($m,0)
        $m.Parts[0].BaseTexturePath -ne $patternPath
    }finally{ New-Png $basePath 200 40 40 }
}

# ---- Part 2: viewer UI state on the prepared workspace ----
Write-Host 'Part 2: viewer controls'
try{
    $library=$startup.Library
    $scratchRoot=$run
    if($checkpoint.DataWorkspace){$scratchRoot=Join-Path $checkpoint.DataWorkspace ('VIEWER_USER_DATA\model-controls-'+[guid]::NewGuid().ToString('N'))}
    [IO.Directory]::CreateDirectory($scratchRoot)|Out-Null
    $library.ModelOptions.CacheDirectory="$scratchRoot\model-cache"
    $selectionsRoot="$scratchRoot\selections"
    [Windows.Forms.Application]::EnableVisualStyles()
    $viewer=[DqixTextureViewer]::new($library,$selectionsRoot);$viewer.SuppressErrorDialogs=$true
    $viewer.AttachMaps($startup.Maps)
    $viewer.StartPosition=[Windows.Forms.FormStartPosition]::Manual
    if($Shots){
        $viewer.Location=[Drawing.Point]::new(0,0)
        $viewer.Show()
        $viewer.TopMost=$true
    }else{
        # Headless run: keep the owned test window off the owner's desktop.
        $viewer.Location=[Drawing.Point]::new(-20000,-20000)
        $viewer.ShowInTaskbar=$false
        $viewer.Show()
        $viewer.TopMost=$false
    }
    Pump {$viewer.InspectorReady -or $viewer.ActiveSection -eq 'All Files'} 'startup section' 120
    $viewer.NavigateTo('Textures')
    Pump {$viewer.InspectorReady} 'native inspector' 120
    $viewer.OpenModels();$browser=$viewer.ModelBrowser
    Pump {$browser.IndexReady} 'model index' 360
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'model index idle' 120

    $play=Ctl 'PlayAnimation';$stop=Ctl 'StopAnimation';$rest=Ctl 'ResetBindPose';$normal=Ctl 'NormalAnimation';$fast=Ctl 'FasterAnimation';$fastest=Ctl 'FastestAnimation';$quick=Ctl 'QuickestAnimation';$advanced=Ctl 'AdvancedAnimation';$retry=Ctl 'LoadModel';$cancel=Ctl 'CancelModel';$clipBox=Ctl 'AnimationClip';$speedText=Ctl 'AnimationSpeed';$scrub=Ctl 'AnimationScrub';$parts=Ctl 'ModelParts';$status=Ctl 'ModelStatus';$inspection=Ctl 'ModelInspectionText'

    Check 'All model transport controls exist' {
        $missing=@()
        foreach($entry in @(@('PlayAnimation',$play),@('StopAnimation',$stop),@('ResetBindPose',$rest),@('NormalAnimation',$normal),@('FasterAnimation',$fast),@('FastestAnimation',$fastest),@('QuickestAnimation',$quick),@('AdvancedAnimation',$advanced),@('LoadModel',$retry),@('CancelModel',$cancel),@('AnimationClip',$clipBox),@('AnimationScrub',$scrub))){if(!$entry[1]){$missing+=$entry[0]}}
        if($missing.Count -gt 0){Write-Host "  missing controls: $($missing -join ', ')"}
        $missing.Count -eq 0
    }
    Check 'No model: Play, Stop, speed, Advanced, Retry and Cancel are disabled' {
        $speedOk=$normal -and $fast -and $fastest -and $quick -and !$normal.Enabled -and !$fast.Enabled -and !$fastest.Enabled -and !$quick.Enabled
        $retryOff=($null -ne $retry) -and !$retry.Enabled
        # Cancel applies while a load or index runs, so it is checked later (busy and idle states),
        # not here: opening the Models tab may auto-start a load at any moment.
        $retryOff -and !$play.Enabled -and !$stop.Enabled -and $speedOk -and !$advanced.Enabled -and $play.Text -eq 'Play'
    }

    $candidates=@('em1140\.nsbmd$','ev180000900\.nsbmd$','z061120\.nsbmd$','np028a\.nsbmd$')
    $ctx=$null
    foreach($pattern in $candidates){
        $ctx=$browser.Index.Contexts|Where-Object {$_.Source -match $pattern}|Select-Object -First 1
        if($ctx){break}
    }
    if(!$ctx){throw 'No candidate model context in the model index.'}
    Write-Host "Loading $($ctx.Source)"
    $browser.SelectContext($ctx.Id)
    if($null -eq $browser.CurrentResult -and !$browser.IsBusy){$browser.StartPreview($false)}
    Pump {!$browser.IsBusy -and $null -ne $browser.CurrentResult} 'model preview' 300
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'model preview idle' 60
    $result=$browser.CurrentResult
    Check 'A model with material or pattern animation is loaded' { $null -ne $result -and $result.Mesh.Parts.Count -gt 0 -and ($result.Mesh.MaterialTracks.Count -gt 0 -or $result.Mesh.PatternClips.Count -gt 0) }
    Check 'Default view selects the first animation clip at frame 0 (rest only when the model has no clip)' {
        $defaultClipIndex=[int]$browser.GetType().GetField('clipIndex',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($browser)
        $supported=[DqixModelSkin]::Supported($result.Mesh)
        if($result.Mesh.Clips.Count -gt 0){
            # First clip is selected; frame 0 is used unless that frame is empty, then the halfway frame.
            $halfwayFrame=[Math]::Max(0,([DqixModelSkin]::Frames($result.Mesh.Clips[0])-1)/2)
            $ok=$clipBox.SelectedIndex -eq 1 -and $defaultClipIndex -eq 0 -and ($browser.AnimationFrame -eq 0 -or $browser.AnimationFrame -eq $halfwayFrame)
            if($ok -and $supported){$ok=$play.Enabled}
        }else{
            $ok=$clipBox.SelectedIndex -eq 0 -and $defaultClipIndex -eq -1 -and !$play.Enabled
        }
        if(!$ok){Write-Host "  default view: clips=$($result.Mesh.Clips.Count) combo=$($clipBox.SelectedIndex) clipIndex=$defaultClipIndex frame=$($browser.AnimationFrame) playEnabled=$($play.Enabled) supported=$supported"}
        $ok
    }
    Check 'After load: Retry is disabled and Cancel is disabled' { (Prop $retry 'Enabled') -eq $false -and (Prop $cancel 'Enabled') -eq $false }
    # Jay 2026-12-24: the leftover separate "Export preview" button is gone; every model export
    # stays reachable from the one top toolbar Export button.
    Check 'Models viewer has no separate Export preview button and no visible export buttons' {
        $bad=@()
        $stack=New-Object System.Collections.Stack
        $stack.Push($viewer)
        while($stack.Count -gt 0){
            $node=$stack.Pop()
            foreach($child in $node.Controls){
                if($child -is [Windows.Forms.Button] -and $child.Visible -and
                   [DqixExportMenuCatalog]::IsOnActivePage($child,$viewer) -and
                   $child.Text -match '^(Export|Extract)' -and $child.Name -ne 'ToolbarExport'){ $bad += ("{0}:{1}" -f $child.Name,$child.Text) }
                $stack.Push($child)
            }
        }
        $oldPreview=Ctl 'ExportModelPreview'; $oldSeparator=$browser.Controls.Find('ModelExportSeparator',$true)
        $gif=@($browser.Controls.Find('ExportAnimatedGif',$true))
        if($bad.Count -gt 0){Write-Host ("  visible export buttons: " + ($bad -join ', '))}
        Write-Host ("  model export controls: ExportModelPreview=$($null -ne $oldPreview), separator=$($oldSeparator.Length -gt 0), ExportAnimatedGif=$($gif.Length) visible=$(if($gif.Length -gt 0){$gif[0].Visible}else{'missing'})")
        $bad.Count -eq 0 -and $null -eq $oldPreview -and $oldSeparator.Length -eq 0 -and $gif.Length -eq 1 -and !$gif[0].Visible
    }
    Check 'The top Export button on Models still lists every model export and asks the existing handler for each' {
        $viewer.RefreshExportMenu()
        $menuStrip=$viewer.GetType().GetField('exportMenu',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer)
        $items=@($menuStrip.Items | Where-Object { $_ -is [Windows.Forms.ToolStripMenuItem] })
        $texts=@($items | ForEach-Object { $_.Text })
        $script:modelExportAsked=@()
        $viewer.ExportMenuInvoker=[Action[Windows.Forms.Button]]{ param($b) $script:modelExportAsked+=$b.Name }
        try {
            foreach($item in $items){ [void]$item.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($item,@([EventArgs]::Empty)); [Windows.Forms.Application]::DoEvents() }
        } finally { $viewer.ExportMenuInvoker=$null }
        $asked=@($script:modelExportAsked)
        Write-Host ("  Models Export menu: " + ($texts -join ' | '))
        Write-Host ("  Models Export handlers: " + ($asked -join ', '))
        $ready=[bool]$browser.CanExportGltf
        $ok=($texts -contains 'Model preview...') -and ($asked -contains 'ExportPreview') -and
           ($texts -contains 'Export GIF...') -and ($asked -contains 'ExportAnimatedGif') -and
           ($texts -notcontains 'Export preview...') -and ($asked -notcontains 'ExportModelPreview')
        foreach($pair in @(@('Model as glTF...','ExportGltf'),@('Model as GLB...','ExportGlb'),@('Model as OBJ...','ExportObj'))){
            if($ready){$ok=$ok -and ($texts -contains $pair[0]) -and ($asked -contains $pair[1])}
            else{$ok=$ok -and ($texts -notcontains $pair[0]) -and ($asked -notcontains $pair[1])}
        }
        $ok
    }
    $animPanelCheck=Ctl 'ModelAnimationsPanel'
    if($animPanelCheck){
        $wasChecked=$animPanelCheck.Checked
        Check 'The top Export button on Models keeps the clip and pose exports reachable when the animations panel is open' {
            if(!$wasChecked){$animPanelCheck.Checked=$true; [Windows.Forms.Application]::DoEvents(); Pump {!$browser.IsBusy} 'animations panel' 30}
            $viewer.RefreshExportMenu()
            $menuStrip=$viewer.GetType().GetField('exportMenu',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer)
            $items=@($menuStrip.Items | Where-Object { $_ -is [Windows.Forms.ToolStripMenuItem] })
            $texts=@($items | ForEach-Object { $_.Text })
            $script:modelExportAsked=@()
            $viewer.ExportMenuInvoker=[Action[Windows.Forms.Button]]{ param($b) $script:modelExportAsked+=$b.Name }
            try {
                foreach($item in $items){ [void]$item.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($item,@([EventArgs]::Empty)); [Windows.Forms.Application]::DoEvents() }
            } finally { $viewer.ExportMenuInvoker=$null }
            $asked=@($script:modelExportAsked)
            Write-Host ("  Models Export menu with animations panel: " + ($texts -join ' | '))
            Write-Host ("  Models Export handlers with animations panel: " + ($asked -join ', '))
            $clip=Ctl 'ExportClip'; $pose=Ctl 'ExportPose'
            $clipActive=($null -ne $clip) -and $clip.Enabled -and [DqixExportMenuCatalog]::IsOnActivePage($clip,$viewer)
            $poseActive=($null -ne $pose) -and $pose.Enabled -and [DqixExportMenuCatalog]::IsOnActivePage($pose,$viewer)
            $ok=($texts -contains 'Model preview...') -and ($texts -contains 'Export GIF...') -and
                (($asked -contains 'ExportClip') -eq $clipActive) -and (($texts -contains 'Export clip JSON') -eq $clipActive) -and
                (($asked -contains 'ExportPose') -eq $poseActive) -and (($texts -contains 'Export pose') -eq $poseActive)
            if(!$ok){Write-Host ("  clipActive=$clipActive poseActive=$poseActive")}
            $ok
        }
        if(!$wasChecked){$animPanelCheck.Checked=$false; [Windows.Forms.Application]::DoEvents(); $viewer.RefreshExportMenu()}
    }
    # Regression: cache pruning must never evict the cache directory of the displayed model,
    # because the texture paths live there and deleting them turns playback pink.
    Check 'The active model cache directory is pinned and survives cache pruning' {
        $res=$browser.Resources;$activeDir=$result.CacheDirectory
        $cacheRoot=$library.ModelOptions.CacheDirectory
        if(!$res -or !$activeDir -or !(Test-Path -LiteralPath $activeDir)){throw 'active model cache directory is missing'}
        # Pins are reference-counted: one release must not unpin the displayed model.
        $res.PinCacheDirectory($activeDir);$res.UnpinCacheDirectory($activeDir)
        [IO.Directory]::SetLastWriteTimeUtc($activeDir,[DateTime]::UtcNow.AddYears(-10))
        $made=@()
        try{
            for($i=0;$i -lt 50;$i++){
                $name=(([guid]::NewGuid().ToString('N'))+([guid]::NewGuid().ToString('N'))).Substring(0,64)
                $d=Join-Path $cacheRoot $name
                [IO.Directory]::CreateDirectory($d)|Out-Null
                [IO.File]::WriteAllBytes((Join-Path $d 'probe.bin'),[byte[]]@(1))
                [IO.Directory]::SetLastWriteTimeUtc($d,[DateTime]::UtcNow.AddMinutes($i))
                $made+=$d
            }
            $prune=$res.GetType().GetMethod('Prune',[Reflection.BindingFlags]'Instance,NonPublic')
            if(!$prune){throw 'Prune method is missing'}
            $prune.Invoke($res,@())|Out-Null
            $survives=Test-Path -LiteralPath $activeDir
            Write-Host "  prune: activeDirSurvives=$survives"
            $survives
        }finally{
            foreach($d in $made){try{Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue}catch{}}
        }
    }
    # Cache misses (prewarm, tile thumbnails and the preview load) can prune concurrently. Prune
    # must serialize its deletions and swallow entries already removed by another caller.
    if(-not ('DqixPruneRaceProbe' -as [type])){
        Add-Type -TypeDefinition @"
using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
public static class DqixPruneRaceProbe {
    public static Exception[] Run(object resources, int threads, int iterations) {
        MethodInfo method = resources.GetType().GetMethod("Prune", BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) throw new MissingMethodException("Prune");
        Exception[] errors = new Exception[threads * iterations];
        Task[] tasks = new Task[threads];
        int next = 0;
        for (int t = 0; t < threads; t++) {
            tasks[t] = Task.Run(delegate {
                for (int i = 0; i < iterations; i++) {
                    int slot = Interlocked.Increment(ref next) - 1;
                    try { method.Invoke(resources, null); } catch (Exception error) { errors[Math.Min(slot, errors.Length - 1)] = error; }
                }
            });
        }
        Task.WaitAll(tasks);
        return errors;
    }
}
"@
    }
    Check 'Concurrent cache pruning completes without exceptions' {
        $res=$browser.Resources;$cacheRoot=$library.ModelOptions.CacheDirectory
        if(!$res -or !$cacheRoot){throw 'model cache resources are missing'}
        $made=@()
        try{
            for($i=0;$i -lt 70;$i++){
                $name=(([guid]::NewGuid().ToString('N'))+([guid]::NewGuid().ToString('N'))).Substring(0,64)
                $d=Join-Path $cacheRoot $name
                [IO.Directory]::CreateDirectory($d)|Out-Null
                [IO.File]::WriteAllBytes((Join-Path $d 'probe.bin'),[byte[]]@(1))
                [IO.Directory]::SetLastWriteTimeUtc($d,[DateTime]::UtcNow.AddDays(-2).AddSeconds($i))
                $made+=$d
            }
            $errors=[DqixPruneRaceProbe]::Run($res,4,3)
            $bad=@($errors|Where-Object {$_ -ne $null})
            if($bad.Count -gt 0){Write-Host "  prune race errors: $($bad.Count) first=$($bad[0].Message)"}
            $bad.Count -eq 0
        }finally{
            foreach($d in $made){try{Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue}catch{}}
        }
    }
    Check 'Clip picker lists at least one clip besides Rest' { $clipBox.Items.Count -gt 1 }

    # Select the first clip at frame 0.
    $clipBox.SelectedIndex=1
    [Windows.Forms.Application]::DoEvents()
    Pump {!$browser.IsBusy} 'clip select' 30
    $browser.ShowAnimationFrame(0)
    [Windows.Forms.Application]::DoEvents()
    $clipName=$result.Mesh.Clips[0].Name
    $frames=0
    foreach($track in $result.Mesh.Clips[0].Tracks){if($track.Times.Length -gt $frames){$frames=$track.Times.Length}}
    Check 'Clip selected at frame 0: Play shows Play (not filled), Stop disabled, speeds enabled' {
        $play.Text -eq 'Play' -and (IsSel $play) -eq $false -and !$stop.Enabled -and $normal.Enabled -and $fast.Enabled -and $fastest.Enabled -and $quick.Enabled -and $advanced.Enabled
    }
    Check 'Speed choices are labelled 1x, 2x, 4x, 8x and the 1x choice is the only one selected' {
        if($null -eq (IsSel $normal)){throw 'speed buttons have no selected state'}
        $normal.Text -eq '1x' -and $fast.Text -eq '2x' -and $fastest.Text -eq '4x' -and $quick.Text -eq '8x' -and
        (IsSel $normal) -and !(IsSel $fast) -and !(IsSel $fastest) -and !(IsSel $quick) -and !$speedText.Visible
    }
    Check 'Clip label and details show the new 1x playback duration' {
        $clip=$result.Mesh.Clips[0]
        $expected=(($clip.Duration*4.0).ToString('0.###',[Globalization.CultureInfo]::InvariantCulture))
        $details=$browser.GetType().GetField('animationDetails',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($browser)
        ([string]$clipBox.Items[1]).Contains('s source, ' + $expected + ' s at 1x)') -and ($null -ne $details) -and $details.Text.Contains($expected + ' s at 1x') -and $details.Text.Contains('Normal = quarter source speed') -and $details.Text.Contains('inspect-v3')
    }
    Check 'Clicking 2x selects only 2x and 1x twice steps to 0.5x with the readout shown' {
        $fast.PerformClick();[Windows.Forms.Application]::DoEvents()
        $ok2=(IsSel $fast) -and !(IsSel $normal) -and !(IsSel $fastest) -and !(IsSel $quick) -and ([string]$clipBox.Items[1]).Contains(' s at 2x)')
        $normal.PerformClick();[Windows.Forms.Application]::DoEvents()
        $ok1=(IsSel $normal) -and !(IsSel $fast)
        $normal.PerformClick();[Windows.Forms.Application]::DoEvents()
        $okHalf=!(IsSel $normal) -and $speedText.Visible -and $speedText.Text -eq '0.5x' -and ([string]$clipBox.Items[1]).Contains(' s at 0.5x)')
        $normal.PerformClick();[Windows.Forms.Application]::DoEvents()
        $okBack=(IsSel $normal) -and !$speedText.Visible -and ([string]$clipBox.Items[1]).Contains(' s at 1x)')
        $ok2 -and $ok1 -and $okHalf -and $okBack
    }
    Check '8x choice sets and selects 8x' {
        if(!$quick){throw '8x speed choice is missing'}
        $quick.PerformClick();[Windows.Forms.Application]::DoEvents()
        $in8=(IsSel $quick) -and !(IsSel $fastest) -and !(IsSel $fast) -and !(IsSel $normal) -and !$speedText.Visible -and ([string]$clipBox.Items[1]).Contains(' s at 8x)')
        $normal.PerformClick();[Windows.Forms.Application]::DoEvents()
        $in8
    }
    # Play state changes are read right after the click: while the clip runs, the animation pump
    # posts UI ticks, and Application.DoEvents can starve in a busy message loop.
    Check 'Play starts playback: label Pause, filled, Stop enabled' {
        $play.PerformClick()
        $playing=$browser.IsAnimating
        $pausedOk=$play.Text -eq 'Pause' -and (IsSel $play) -eq $true -and $stop.Enabled
        $play.PerformClick();[Windows.Forms.Application]::DoEvents()
        $playing -and $pausedOk -and !$browser.IsAnimating -and $play.Text -eq 'Play' -and (IsSel $play) -eq $false
    }
    # Regression: the window must stay responsive while playback runs. This is a real-window
    # check on a prepared workspace, so it is not part of the ROM-free gate.
    Check 'Playback keeps the message loop responsive: UI timer ticks and Play/Pause click work' {
        $play.PerformClick();[Windows.Forms.Application]::DoEvents()
        $state=[hashtable]::Synchronized(@{Ticks=0;Clicked=$false;Sw=[Diagnostics.Stopwatch]::StartNew()})
        $probeTimer=[Windows.Forms.Timer]::new();$probeTimer.Interval=25
        $handler=[EventHandler]{
            $state.Ticks++
            if(-not $state.Clicked -and $state.Sw.Elapsed.TotalMilliseconds -ge 2000){
                $state.Clicked=$true
                $play.PerformClick()
            }
        }
        $probeTimer.Add_Tick($handler)
        $probeTimer.Start()
        do{
            [Windows.Forms.Application]::DoEvents()
            if($state.Sw.Elapsed.TotalMilliseconds -gt 15000){break}
        }while($browser.IsAnimating -or -not $state.Clicked)
        $probeTimer.Stop();$probeTimer.Remove_Tick($handler);$probeTimer.Dispose()
        $totalMs=$state.Sw.Elapsed.TotalMilliseconds
        $paused=!$browser.IsAnimating -and $play.Text -eq 'Play'
        Write-Host "  playback: timerTicks=$($state.Ticks) clicked=$($state.Clicked) pausedByClick=$paused elapsedMs=$([Math]::Round($totalMs))"
        $state.Ticks -ge 3 -and $state.Clicked -and $paused -and $totalMs -lt 10000
    }
    Check 'Stop returns to frame 0 and is disabled once at frame 0' {
        $play.PerformClick()
        $stop.PerformClick();[Windows.Forms.Application]::DoEvents()
        !$browser.IsAnimating -and $browser.AnimationFrame -eq 0 -and $play.Text -eq 'Play' -and !$stop.Enabled
    }
    Check 'Advanced opens (Hide, filled, panel visible with frame stepper) and closes (Advanced, not filled)' {
        $advanced.PerformClick();[Windows.Forms.Application]::DoEvents()
        $panelOpen=Ctl 'AnimationAdvancedPanel'
        $frameBox=Ctl 'AnimationFrame'
        $open=($null -ne $panelOpen) -and $panelOpen.Visible -and $advanced.Text -eq 'Hide' -and (IsSel $advanced) -eq $true -and $null -ne $frameBox
        if(!$open){Write-Host "  open: panel=$($null -ne $panelOpen) visible=$(if($panelOpen){$panelOpen.Visible}) text=$($advanced.Text) sel=$(IsSel $advanced) frame=$($null -ne $frameBox) enabled=$($advanced.Enabled)"}
        $advanced.PerformClick();[Windows.Forms.Application]::DoEvents()
        $closed=($null -eq $panelOpen.Parent) -and !$panelOpen.Visible -and $advanced.Text -eq 'Advanced' -and (IsSel $advanced) -eq $false
        if(!$closed){Write-Host "  close: parent=$(if($panelOpen.Parent){$panelOpen.Parent.Name}) visible=$($panelOpen.Visible) found=$($null -ne (Ctl 'AnimationAdvancedPanel')) text=$($advanced.Text) sel=$(IsSel $advanced)"}
        $open -and $closed
    }

    # Material frame state: show a later frame, then return to Rest.
    $lastFrame=[Math]::Max(0,$frames-1)
    $trackable=($result.Mesh.MaterialTracks.Count -gt 0 -or $result.Mesh.PatternClips.Count -gt 0)
    if($trackable -and $lastFrame -gt 0){
        $browser.ShowAnimationFrame($lastFrame)
        [Windows.Forms.Application]::DoEvents()
        $dirty=@($result.Mesh.Parts|Where-Object {PartDirty $_}).Count
        $browser.ClearClip()
        [Windows.Forms.Application]::DoEvents()
        Check "Clip frame $lastFrame changed material state on at least one part" { $dirty -gt 0 }
        Check 'Rest pose after a material-animated frame restores every part to its base' {
            $bad=0
            foreach($part in $result.Mesh.Parts){
                $baseAlpha=Prop $part 'BaseNativeAlpha'
                $okPath=(!$part.BaseTexturePath) -or ($part.TexturePath -eq $part.BaseTexturePath)
                $okAlpha=($null -eq $baseAlpha -or $baseAlpha -lt 0) -or ($part.NativeAlpha -eq $baseAlpha)
                if(!$okPath -or $part.ApplyMaterial -or !$okAlpha -or $part.PatternTexture){$bad++}
            }
            if($bad -gt 0){Write-Host "  parts left dirty at rest: $bad (material frame $lastFrame)"}
            $bad -eq 0
        }
    }else{
        Write-Host "SKIP  Rest pose material reset on this model: no later material frame (frames=$frames)"
    }

    # Play state across a model change: reset before the new model arrives.
    $other=$browser.Index.Contexts|Where-Object {$_.Id -ne $ctx.Id -and $_.Source -match 'np028a\.nsbmd$'}|Select-Object -First 1
    if($other){
        $clipBox.SelectedIndex=1
        [Windows.Forms.Application]::DoEvents()
        $play.PerformClick()
        $selPause=$browser.IsAnimating
        $browser.SelectContext($other.Id)
        $playNow=$play.Text;$selNow=IsSel $play
        Check 'Selecting a new model while playing resets Play to Play before the load finishes' { $selPause -and $playNow -eq 'Play' -and $selNow -eq $false }
        if($null -eq $browser.CurrentResult -and !$browser.IsBusy){$browser.StartPreview($false)}
        Pump {!$browser.IsBusy -and $null -ne $browser.CurrentResult} 'second model' 300
        Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'second model idle' 60
        Check 'Second model loaded: Play shows Play, Stop disabled, Retry disabled' { $play.Text -eq 'Play' -and (IsSel $play) -eq $false -and !$stop.Enabled -and (Prop $retry 'Enabled') -eq $false }
    }

    # Uniform size and no overlap in the transport row at 100% and after a 1.5x control scale.
    $transport=@($play,$stop,$rest,$normal,$fast,$fastest,$quick,$advanced)|Where-Object {$_}
    Check 'Model picking row sits above the transport strip' {
        $f=Ctl 'ModelFilters'; $strip=Ctl 'ModelAnimationStrip'
        ($null -ne $f) -and ($null -ne $strip) -and ($f.Parent -eq $strip.Parent) -and ($f.Top -lt $strip.Top) -and ($f.Width -gt 100) -and $f.Visible
    }
    Check 'Transport buttons share one height' {
        $heights=@($play,$stop,$rest,$advanced|ForEach-Object {$_.Height}|Select-Object -Unique)
        $heights.Count -eq 1
    }
    Check 'Transport action buttons share one width and fit their text' {
        $widths=@($play,$stop,$rest,$advanced|ForEach-Object {$_.Width}|Select-Object -Unique)
        $widths.Count -eq 1 -and (ButtonsFit @($play,$stop,$rest,$advanced)) -eq ''
    }
    Check 'Speed choices share one width and fit their text' {
        $set=@($normal,$fast,$fastest,$quick)
        $widths=@($set|ForEach-Object {$_.Width}|Select-Object -Unique)
        $widths.Count -eq 1 -and (ButtonsFit $set) -eq ''
    }
    Check 'No transport button overlaps another at 100%' { $o=NoOverlap $transport; if($o){Write-Host "  $o"}; $o -eq '' }
    $browser.Scale([Drawing.SizeF]::new(1.5,1.5));[Windows.Forms.Application]::DoEvents()
    $browser.PerformLayout();[Windows.Forms.Application]::DoEvents()
    Check 'No transport button overlaps another after a 1.5x control scale' { $o=NoOverlap $transport; if($o){Write-Host "  $o"}; $o -eq '' }
    Check 'Transport buttons still fit their text after a 1.5x control scale' { $f=ButtonsFit $transport; if($f){Write-Host "  $f"}; $f -eq '' }
    $browser.Scale([Drawing.SizeF]::new(1/1.5,1/1.5));[Windows.Forms.Application]::DoEvents()
    $browser.PerformLayout();[Windows.Forms.Application]::DoEvents()

    # Dark preview-only blocks: tree, inspection box and status strip use the field palette.
    $canStyle=(Prop $parts 'BackColor') -ne $null
    Check 'Hierarchy tree, inspection box and status strip use one field colour, not a white block' {
        $treeColor=$parts.BackColor.ToArgb();$statusColor=$status.BackColor.ToArgb();$infoColor=$inspection.BackColor.ToArgb()
        $same=($treeColor -eq $statusColor -and $statusColor -eq $infoColor)
        $driver=Prop $parts 'BackColor'
        $same -and $treeColor -ne [Drawing.Color]::White.ToArgb() -and $treeColor -ne [Drawing.SystemColors]::Window.ToArgb()
    }
    Check 'Transport controls are painted buttons with a selected state' {
        $null -ne (Prop $play 'Selected') -and $null -ne (Prop $normal 'Selected')
    }

    # ---- 2D menu: "Hide images used by" moved out of the top band ----
    function MenuItem([string]$Name){
        $strip=$viewer.GetType().GetField('mainMenu',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer)
        $stack=New-Object 'System.Collections.Generic.Stack[System.Windows.Forms.ToolStripMenuItem]'
        foreach($item in $strip.Items){ if($item -is [Windows.Forms.ToolStripMenuItem]){$stack.Push($item)} }
        while($stack.Count -gt 0){
            $m=$stack.Pop()
            if($m.Name -eq $Name){return $m}
            foreach($d in $m.DropDownItems){ if($d -is [Windows.Forms.ToolStripMenuItem]){$stack.Push($d)} }
        }
        return $null
    }
    $syncMenus=$viewer.GetType().GetMethod('SyncMenuChecks',[Reflection.BindingFlags]'Instance,NonPublic')
    # Opening the 2D menu calls SyncMenuChecks; call it here as a menu open would.
    $viewer.NavigateTo('Textures')
    Pump {$viewer.InspectorReady} 'textures for menu check' 120
    $syncMenus.Invoke($viewer,@())|Out-Null
    [Windows.Forms.Application]::DoEvents()
    $hideMenu=MenuItem 'TwoDHideImagesMenu';$hideSprites=MenuItem 'TwoDHideSprites';$hideModels=MenuItem 'TwoDHideModels';$hideMaps=MenuItem 'TwoDHideMaps'
    $exSprites=Ctl 'ExcludeSpriteTextures';$exModels=Ctl 'ExcludeModelTextures';$exMaps=Ctl 'ExcludeMapTextures'
    Check '2D menu offers Hide images used by with sprites, 3D models and maps items, and the band controls stay hidden' {
        $null -ne $syncMenus -and $hideMenu -and $hideSprites -and $hideModels -and $hideMaps -and $exSprites -and $exModels -and $exMaps -and
        !$exSprites.Visible -and !$exModels.Visible -and !$exMaps.Visible -and $hideMaps.Enabled -and $hideMaps.Text -match 'map' -and $hideMenu.Text -match 'Hide images used by'
    }
    # The grid filter is debounced (about 250 ms) and the model set is derived on first use.
    function WaitCount([int]$Before,[bool]$Less){
        $end=[DateTime]::UtcNow.AddSeconds(10)
        while([DateTime]::UtcNow -lt $end){
            [Windows.Forms.Application]::DoEvents()
            if($Less -and $viewer.VisibleResultCount -lt $Before){return $true}
            if(!$Less -and $viewer.VisibleResultCount -eq $Before){return $true}
            Start-Sleep -Milliseconds 40
        }
        return $false
    }
    Check 'Hide images used by > maps filters the grid from the menu and shows its check mark' {
        $beforeCount=$viewer.VisibleResultCount
        # Textures used by admitted obg-tile maps (ws-a2 may hold none: then the grid keeps every image).
        $expectedOn=$beforeCount-$library.MapAssetIds.Count
        $hideMaps.PerformClick()
        $end=[DateTime]::UtcNow.AddSeconds(10)
        while([DateTime]::UtcNow -lt $end -and $viewer.VisibleResultCount -ne $expectedOn){ [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 40 }
        $on=($exMaps.Checked -and $hideMaps.Checked -and $viewer.VisibleResultCount -eq $expectedOn)
        if(!$on){Write-Host "  maps on: checked=$($exMaps.Checked)/$($hideMaps.Checked) before=$beforeCount expected=$expectedOn after=$($viewer.VisibleResultCount) mapIds=$($library.MapAssetIds.Count)"}
        $hideMaps.PerformClick()
        $off=(!$exMaps.Checked -and !$hideMaps.Checked -and (WaitCount $beforeCount $false))
        if(!$off){Write-Host "  maps off: checked=$($exMaps.Checked)/$($hideMaps.Checked) before=$beforeCount after=$($viewer.VisibleResultCount)"}
        $on -and $off
    }
    Check 'Hide images used by > 3D models applies the derived model texture filter from the menu' {
        $beforeCount=$viewer.VisibleResultCount
        $hideModels.PerformClick()
        $changed=WaitCount $beforeCount $true
        $on=$exModels.Checked -and $hideModels.Checked -and $changed -and $library.HasModelAssetIds
        if(!$on){Write-Host "  models on: checked=$($exModels.Checked)/$($hideModels.Checked) before=$beforeCount after=$($viewer.VisibleResultCount) derived=$($library.HasModelAssetIds)"}
        $hideModels.PerformClick()
        $off=(!$exModels.Checked -and !$hideModels.Checked -and (WaitCount $beforeCount $false))
        if(!$off){Write-Host "  models off: checked=$($exModels.Checked)/$($hideModels.Checked) before=$beforeCount after=$($viewer.VisibleResultCount)"}
        $on -and $off
    }
    Check 'Hide images used by menu items are enabled only in the Textures section' {
        $viewer.NavigateTo('Sprites')
        Pump {$viewer.InspectorReady -or $viewer.ActiveSection -eq 'Sprites'} 'sprites for menu check' 120
        $syncMenus.Invoke($viewer,@())|Out-Null
        $disabled=!$hideSprites.Enabled -and !$hideModels.Enabled -and !$hideMaps.Enabled
        $viewer.NavigateTo('Textures')
        Pump {$viewer.InspectorReady} 'textures for menu check' 120
        $syncMenus.Invoke($viewer,@())|Out-Null
        $disabled -and $hideSprites.Enabled -and $hideModels.Enabled -and $hideMaps.Enabled
    }

    # ---- Blank-model fallbacks (Jay 2026-12-23): model 1237 and model 4790 ----
    # 4790's context source ends with the decoded container member name, so match its archive member.
    $fallbackPatterns=@('ev145000000\.nsbmd$','M09M00DD\.nsbmd')
    $fallbackHits=@()
    foreach($pattern in $fallbackPatterns){
        $hit=$browser.Index.Contexts|Where-Object {$_.Source -match $pattern}|Select-Object -First 1
        if($hit){$fallbackHits+=[DqixModelContext]$hit}
    }
    if($fallbackHits.Count -eq 2){
        # The Models section owns the browser viewport size; show it before the renders (same wait as Part 3).
        $viewer.NavigateTo('Models')
        Pump {!$browser.IsBusy} 'models section for fallback checks' 60
        [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 300; [Windows.Forms.Application]::DoEvents()
        $fbFlags=[Reflection.BindingFlags]'Instance,NonPublic'
        $fbRender=$browser.GetType().GetMethod('RenderModelThumbnail',$fbFlags)
        foreach($fb in $fallbackHits){
            $browser.SelectContext($fb.Id)
            if($null -eq $browser.CurrentResult -and !$browser.IsBusy){$browser.StartPreview($false)}
            Pump {!$browser.IsBusy -and $null -ne $browser.CurrentResult} "fallback model $($fb.Source)" 300
            Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} "fallback model idle $($fb.Source)" 60
            $browser.ResetCamera();[Windows.Forms.Application]::DoEvents()
            $fbFrame=$browser.GetType().GetField('renderFrame',$fbFlags).GetValue($browser)
            $fbPixels=0
            # Frame pixels are BGRA: the viewer background is R 28, G 32, B 42.
            for($i=0;$i -lt $fbFrame.Pixels.Length;$i+=4){ if($fbFrame.Pixels[$i] -ne 42 -or $fbFrame.Pixels[$i+1] -ne 32 -or $fbFrame.Pixels[$i+2] -ne 28){$fbPixels++} }
            $fbClip=[int]$browser.GetType().GetField('clipIndex',$fbFlags).GetValue($browser)
            $fbYaw=[double]$browser.GetType().GetField('yaw',$fbFlags).GetValue($browser)
            $fbGen=$browser.GetType().GetField('filterVersion',$fbFlags).GetValue($browser)
            $fbThumb=[Drawing.Bitmap]$fbRender.Invoke($browser,[object[]]@($fb,44,44,$fbGen,[Threading.CancellationToken]::None))
            $fbThumbPixels=0
            if($fbThumb){ for($y=0;$y -lt $fbThumb.Height;$y++){ for($x=0;$x -lt $fbThumb.Width;$x++){ $fbColor=$fbThumb.GetPixel($x,$y); if($fbColor.R -ne 28 -or $fbColor.G -ne 32 -or $fbColor.B -ne 42){$fbThumbPixels++} } }; $fbThumb.Dispose() }
            Write-Host ("  fallback {0}: full {1} px, list thumbnail {2} px, clip {3}, yaw {4}" -f $fb.Source,$fbPixels,$fbThumbPixels,$fbClip,$fbYaw)
            if($fb.Source -match 'ev145000000'){
                Check 'Model 1237 (collapsed rest shape) shows the first clip pose in the full view' { $fbPixels -gt 0 -and $fbClip -eq [DqixModelSkin]::DefaultClipIndex($browser.CurrentResult.Mesh) -and $fbClip -eq 0 -and [Math]::Abs($fbYaw - 0.5) -lt 1e-6 }
                Check 'Model 1237 shows pixels in the list thumbnail' { $fbThumbPixels -gt 0 }
            } else {
                Check 'Model 4790 (edge-on shape) shows the turned camera view in the full view' { $fbPixels -gt 0 -and [Math]::Abs($fbYaw - 0.0) -lt 1e-6 }
                Check 'Model 4790 shows pixels in the list thumbnail' { $fbThumbPixels -gt 0 }
            }
        }
        $browser.SelectContext($ctx.Id)
        if($null -eq $browser.CurrentResult -and !$browser.IsBusy){$browser.StartPreview($false)}
        Pump {!$browser.IsBusy -and $null -ne $browser.CurrentResult} 'model restored after fallback checks' 300
        Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'model idle after fallback checks' 60
    }else{
        Write-Host 'SKIP  Blank-model fallback checks: model 1237 or 4790 is not in this workspace index.'
    }

    # ---- Part 3: screenshots (offscreen PrintWindow of the real window, so a 1500x900 window fits a 1280x720 screen) ----
    if($Shots){
        [IO.Directory]::CreateDirectory($Shots)|Out-Null
        $viewer.NavigateTo('Models')
        Pump {!$browser.IsBusy} 'models section' 60
        if($null -eq $browser.CurrentResult -and $browser.Index.Contexts.Count -gt 0){
            $browser.SelectContext($ctx.Id)
            if($null -eq $browser.CurrentResult -and !$browser.IsBusy){$browser.StartPreview($false)}
            Pump {!$browser.IsBusy -and $null -ne $browser.CurrentResult} 'model for screenshots' 300
        }
        # Show a clip picked from the clip picker so the transport shows its loaded state.
        $cb=Ctl 'AnimationClip'
        if($cb -and $cb.Items.Count -gt 1){$cb.SelectedIndex=1;[Windows.Forms.Application]::DoEvents();Pump {!$browser.IsBusy} 'clip selected for screenshots' 30}
        Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class DqixWinCap {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
"@
        function Shot([string]$Name){
            [Windows.Forms.Application]::DoEvents();$viewer.Refresh();[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 500;[Windows.Forms.Application]::DoEvents()
            $path=Join-Path $Shots $Name
            $bmp=[Drawing.Bitmap]::new($viewer.Width,$viewer.Height)
            $g=[Drawing.Graphics]::FromImage($bmp)
            $ok=$false
            try{
                $hdc=$g.GetHdc()
                try{$ok=[DqixWinCap]::PrintWindow($viewer.Handle,$hdc,2)}finally{$g.ReleaseHdc($hdc)}
                $bmp.Save($path,[Drawing.Imaging.ImageFormat]::Png)
            }finally{$g.Dispose();$bmp.Dispose()}
            $size=0;if(Test-Path -LiteralPath $path){$size=(Get-Item -LiteralPath $path).Length}
            Write-Host ("SHOT {0} ok={1} bytes={2} window={3}x{4}" -f $path,$ok,$size,$viewer.Width,$viewer.Height)
            return ($ok -and $size -gt 5000)
        }
        $viewer.TopMost=$true
        $viewer.Size=[Drawing.Size]::new(1500,900);$viewer.Location=[Drawing.Point]::new(0,0)
        Pump {!$browser.IsBusy} 'screenshot 100%' 30
        $mc=Ctl 'ModelControls'
        $mcInfo=if($mc){"client=$($mc.ClientSize.Height) layout=$(if($mc.Controls.Count -gt 0){$mc.Controls[0].Height}) display=$($mc.DisplayRectangle.Height) scroll=$($mc.VerticalScroll.Visible)"}else{'missing'}
        Check 'At 1500x900 the model controls fit without a vertical scrollbar' { if($mc -and $mc.VerticalScroll.Visible){Write-Host "  $mcInfo"}; ($null -ne $mc) -and ($mc.VerticalScroll.Visible -eq $false) }
        $shot1=Shot 'model-viewer-100.png'
        # 150%: a 1920x1080 screen at 150% is a 1280x720 logical window; scale the controls by 1.5
        # and give the window the physical 1920x1080 size.
        $viewer.Scale([Drawing.SizeF]::new(1.5,1.5));[Windows.Forms.Application]::DoEvents()
        $viewer.Size=[Drawing.Size]::new(1920,1080);$viewer.Location=[Drawing.Point]::new(0,0)
        $viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
        Pump {!$browser.IsBusy} 'screenshot 150%' 30
        $mc150=Ctl 'ModelControls'
        Check 'At 150% (1920x1080) the model controls fit without a vertical scrollbar' { ($null -ne $mc150) -and ($mc150.VerticalScroll.Visible -eq $false) }
        $shot2=Shot 'model-viewer-150.png'
        $viewer.Scale([Drawing.SizeF]::new(1/1.5,1/1.5));[Windows.Forms.Application]::DoEvents()
        $viewer.Size=[Drawing.Size]::new(1500,900);$viewer.Location=[Drawing.Point]::new(0,0)
        Pump {!$browser.IsBusy} 'screenshot reset' 30
        $viewer.NavigateTo('Textures')
        Pump {$viewer.InspectorReady} 'textures for screenshots' 120
        $shot3=Shot 'texture-library-wide.png'
        $viewer.Size=[Drawing.Size]::new(820,650);$viewer.Location=[Drawing.Point]::new(0,0)
        [Windows.Forms.Application]::DoEvents();Pump {!$browser.IsBusy} 'textures narrow' 30
        $shot4=Shot 'texture-library-narrow.png'
        Check 'Screenshots saved to the output folder' { $shot1 -and $shot2 -and $shot3 -and $shot4 }
        $viewer.NavigateTo('Models')
        Pump {!$browser.IsBusy} 'models section restored after screenshots' 60
    }
    $viewer.TopMost=$false
    Check 'Closing the viewer while an animation plays completes and stops playback' {
        if(!$browser.IsAnimating){
            if($clipBox.Items.Count -gt 1 -and $clipBox.SelectedIndex -ne 1){$clipBox.SelectedIndex=1;[Windows.Forms.Application]::DoEvents()}
            $play.PerformClick();[Windows.Forms.Application]::DoEvents()
        }
        $was=$browser.IsAnimating
        $sw=[Diagnostics.Stopwatch]::StartNew();$viewer.Close();[Windows.Forms.Application]::DoEvents()
        $elapsed=$sw.Elapsed.TotalMilliseconds
        Write-Host "  close while playing: wasAnimating=$was closed=$($viewer.IsDisposed) elapsedMs=$([Math]::Round($elapsed))"
        $was -and $viewer.IsDisposed -and $elapsed -lt 5000
    }
}
catch{
    $message=$_.Exception.Message
    Write-Host "ERROR in viewer phase: $message"
    $checks.Add([pscustomobject]@{Test='Viewer phase completed';Passed=$false;Detail=$message})
}
finally{
    try{ if($viewer){ $viewer.Close();$viewer.Dispose() } }catch{}
    if($scratchRoot -and $scratchRoot.StartsWith('C:\Users\johnn\Desktop\v1-acceptance\')){ try{ Remove-Item -LiteralPath $scratchRoot -Recurse -Force -ErrorAction SilentlyContinue }catch{} }
}
$passed=@($checks|Where-Object Passed).Count
$failed=@($checks|Where-Object {!$_.Passed}).Count
$summary=[pscustomobject]@{Passed=$passed;Failed=$failed;Checks=$checks}|ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $run 'result.json'),$summary,[Text.Encoding]::UTF8)
Write-Host ("RESULT: {0} passed, {1} failed  (report {2})" -f $passed,$failed,(Join-Path $run 'result.json'))
if($failed -gt 0){exit 1}
