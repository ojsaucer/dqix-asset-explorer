[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh powershell.exe -STA process.'}
$TestRoot=[IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($TestRoot)
[void][IO.Directory]::CreateDirectory((Join-Path $TestRoot 'cache'))
. (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Initialize-DqixSymbolsHelpers.ps1')
Add-Type -AssemblyName System.Windows.Forms

Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
public static class DqixGpuLifetimeNativeProbe {
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process, uint flags);
    public static uint GdiObjects() { using (var p = Process.GetCurrentProcess()) return GetGuiResources(p.Handle, 0); }
    public static uint UserObjects() { using (var p = Process.GetCurrentProcess()) return GetGuiResources(p.Handle, 1); }
    public static string InvokeOnWorker(Action action) {
        Exception failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception error) { failure = error; } });
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        return failure == null ? "" : failure.GetType().Name + ": " + failure.Message;
    }
    public static string DisposeOnWorker(object target) {
        Exception failure = null;
        var thread = new Thread(() => { try { target.GetType().GetMethod("Dispose").Invoke(target, null); } catch (TargetInvocationException error) { failure = error.InnerException ?? error; } catch (Exception error) { failure = error; } });
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        return failure == null ? "" : failure.GetType().Name + ": " + failure.Message;
    }
}
'@

$script:checks=0
function Assert([bool]$condition,[string]$message){if(!$condition){throw "FAIL: $message"};$script:checks++;Write-Host "PASS: $message"}
function New-TestMesh([string]$name,[double]$offset){
    $mesh=[DqixModelMesh]::new()
    $mesh.ModelName=$name
    $mesh.InstanceWorld=[Windows.Media.Media3D.Matrix3D]::Identity
    $points=[Windows.Media.Media3D.Point3D[]]@(
        [Windows.Media.Media3D.Point3D]::new(-0.8+$offset,-0.6,0),
        [Windows.Media.Media3D.Point3D]::new(0.8+$offset,-0.6,0),
        [Windows.Media.Media3D.Point3D]::new($offset,0.8,0))
    $part=[DqixModelPart]::new()
    $part.ModelName=$name
    $part.HasFlatColor=$true
    $part.FlatR=64+[int]($offset*10);$part.FlatG=164;$part.FlatB=212
    $part.DoubleSided=$true
    foreach($point in $points){$part.Positions.Add($point)}
    $part.Indices.Add(0);$part.Indices.Add(1);$part.Indices.Add(2)
    $mesh.Parts.Add($part)
    $mesh.BindPositions=$points
    $mesh.InfluenceCount=[int[]]@(1,1,1)
    $mesh.InfluenceJoint=[int[]]::new(15)
    $mesh.InfluenceWeight=[double[]]::new(15)
    for($vertex=0;$vertex -lt 3;$vertex++){$mesh.InfluenceWeight[$vertex*5]=1.0}
    $mesh.JointNames.Add('root')
    $mesh.JointParent=[int[]]@(-1)
    $mesh.JointStaticAbove=[Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $mesh.JointRestLocal=[Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $mesh.JointInverseBind=[Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $mesh.JointHasMesh=[bool[]]@(true)
    $mesh.JointShapeCount=[int[]]@(1)
    $clip=[DqixModelClip]::new();$clip.Name='move';$clip.Duration=1.0
    $track=[DqixModelJointTrack]::new();$track.Joint=0;$track.Times=[double[]]@(0.0,0.5,1.0)
    $moved=[Windows.Media.Media3D.Matrix3D]::new(1,0,0,0,0,1,0,0,0,0,1,0,0.25,0,0,1)
    $track.Frames=[Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity,$moved,[Windows.Media.Media3D.Matrix3D]::Identity)
    $clip.Tracks.Add($track);$mesh.Clips.Add($clip)
    return $mesh
}
function Pump([int]$count=3){for($i=0;$i -lt $count;$i++){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 18}}

$oldBackend=[Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND','Process')
$oldLegacyRenderer=[Environment]::GetEnvironmentVariable('DQIX_MODEL_LEGACY_WPF','Process')
$browser=$null
try {
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND','opengl','Process')
    [Environment]::SetEnvironmentVariable('DQIX_MODEL_LEGACY_WPF','0','Process')
    $options=[DqixModelOptions]::new();$options.Workspace=$TestRoot;$options.CacheDirectory='cache';$options.CodeDirectory=(Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
    $helperNames=@('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs')
    foreach($name in $helperNames){
        $path=Get-ChildItem -LiteralPath (Join-Path $options.CodeDirectory 'src\DqixDesktop') -Recurse -File -Filter $name |
            Where-Object {$_.FullName -notmatch '[\\/](bin|obj)[\\/]'} | Select-Object -First 1 -ExpandProperty FullName
        if(!$path){throw "Model helper not found: $name"}
        $options.HelperHashes.Add($name,(Get-FileHash -LiteralPath $path).Hash)
    }
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$TestRoot,[string[]]@())
    $library.ModelOptions=$options
    $currentResultProperty=[DqixModelBrowser].GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic')
    $currentResultSetter=$currentResultProperty.GetSetMethod($true)
    $renderMethod=[DqixModelBrowser].GetMethod('RenderSoftwareFrame',[Reflection.BindingFlags]'Instance,NonPublic')
    $presentSoftwareMethod=[DqixModelBrowser].GetMethod('PresentSoftware',[Reflection.BindingFlags]'Instance,NonPublic')
    $animatingField=[DqixModelBrowser].GetField('animating',[Reflection.BindingFlags]'Instance,NonPublic')
    $gpuField=[DqixModelBrowser].GetField('gpuViewport',[Reflection.BindingFlags]'Instance,NonPublic')
    $surfaceField=[DqixModelBrowser].GetField('surface',[Reflection.BindingFlags]'Instance,NonPublic')
    $viewportBackendField=[DqixGpuViewport].GetField('backend',[Reflection.BindingFlags]'Instance,NonPublic')
    $backendContextField=$null
    $frameCounter=[hashtable]::Synchronized(@{Value=0})
    $startGdi=[DqixGpuLifetimeNativeProbe]::GdiObjects()
    $startUser=[DqixGpuLifetimeNativeProbe]::UserObjects()
    $lastRenderedTrianglesProperty=[DqixModelBrowser].GetProperty('LastRenderedTriangles',[Reflection.BindingFlags]'Instance,Public,NonPublic')
    $frameEventField=[DqixModelBrowser].GetField('FrameRendered',[Reflection.BindingFlags]'Instance,NonPublic')
    if($null -eq $frameEventField){throw 'FrameRendered backing field was not found.'}
    $emptyBrowser=[DqixModelBrowser]::new($library,$options)
    $emptyBrowser.Dispose();$emptyBrowser.Dispose()
    Assert ($null -eq $gpuField.GetValue($emptyBrowser)) 'Dispose is safe and idempotent when no GPU viewport was created'
    for($cycle=0;$cycle -lt 20;$cycle++){
        $browser=[DqixModelBrowser]::new($library,$options)
        $frameHandler=([Action[DqixModelFrame,string,string]]{param($frame,$backend,$reason)$frameCounter['Value']++}.GetNewClosure())
        $frameEventField.SetValue($browser,$frameHandler)
        $meshA=New-TestMesh "model-$cycle-a" -0.1
        $meshB=New-TestMesh "model-$cycle-b" 0.1
        $resultA=[DqixModelResult]::new();$resultA.Mesh=$meshA;$resultA.ContextId="model-$cycle-a"
        $resultB=[DqixModelResult]::new();$resultB.Mesh=$meshB;$resultB.ContextId="model-$cycle-b"
        [void]$currentResultSetter.Invoke($browser,[object[]]@($resultA))
        [void]$presentSoftwareMethod.Invoke($browser,[object[]]@($resultA))
        if($null -eq $surfaceField.GetValue($browser)){throw 'Model browser did not create its preview surface.'}
        $browser.SetExternalRenderSize(96,96)
        $browser.PlayAnimation('move')
        Pump 3
        Assert ([bool]$animatingField.GetValue($browser)) "Cycle $($cycle+1): real animation timer is active before the model swap"
        [void]$currentResultSetter.Invoke($browser,[object[]]@($resultB))
        $framesBeforeSwap=$frameCounter['Value']
        [void]$renderMethod.Invoke($browser,[object[]]@($resultB))
        Pump 3
        Assert ([bool]$animatingField.GetValue($browser)) "Cycle $($cycle+1): playback remains active after the model swap"
        $renderedTriangles=[int]$lastRenderedTrianglesProperty.GetValue($browser)
        Assert ($frameCounter['Value'] -gt $framesBeforeSwap) "Cycle $($cycle+1): replacement model emits a presented frame (triangles=$renderedTriangles)"
        $viewport=$gpuField.GetValue($browser)
        Assert ($null -ne $viewport) "Cycle $($cycle+1): GPU viewport exists after the model swap"
        $backend=$viewportBackendField.GetValue($viewport)
        if($null -eq $backend){throw "Cycle $($cycle+1): GPU renderer did not initialize: $($browser.GpuStatus)"}
        if($null -eq $backendContextField){$backendContextField=$backend.GetType().GetField('context',[Reflection.BindingFlags]'Instance,Public,NonPublic')}
        $nativeContext=$backendContextField.GetValue($backend)
        Assert ($null -ne $nativeContext) "Cycle $($cycle+1): native WGL context exists before teardown"
        $wglFields=@{}
        foreach($name in @('context','hdc','window')){$wglFields[$name]=$nativeContext.GetType().GetField($name,[Reflection.BindingFlags]'Instance,NonPublic')}
        if($cycle -eq 0){
            $workerFailure=[DqixGpuLifetimeNativeProbe]::DisposeOnWorker($viewport)
            Assert ($workerFailure -like 'InvalidOperationException:*') 'A non-owner thread cannot dispose a live GPU viewport'
            Assert ($null -ne $viewportBackendField.GetValue($viewport)) 'Rejected cross-thread dispose leaves the context available to its owner'
        }
        $browserToDispose=$browser
        $browserToDispose.Dispose()
        $browserToDispose.Dispose()
        Assert ($null -eq $gpuField.GetValue($browserToDispose)) "Cycle $($cycle+1): model browser clears its GPU viewport on dispose"
        $browser=$null
        Assert ($null -eq $backendContextField.GetValue($backend)) "Cycle $($cycle+1): WGL context is released on dispose"
        foreach($name in @('context','hdc','window')){
            $handle=$wglFields[$name].GetValue($nativeContext)
            Assert ($handle -eq [IntPtr]::Zero) "Cycle $($cycle+1): WGL $name handle is zero after teardown"
        }
        $gdi=[DqixGpuLifetimeNativeProbe]::GdiObjects();$user=[DqixGpuLifetimeNativeProbe]::UserObjects()
    }
    Write-Host "RESULT: $script:checks passed; 20 model swap/playback/teardown cycles; presentedFrames=$($frameCounter['Value']); WGL HGLRC/HDC/HWND zeroed after every teardown; GDI baseline/final=$startGdi/$([DqixGpuLifetimeNativeProbe]::GdiObjects()); USER baseline/final=$startUser/$([DqixGpuLifetimeNativeProbe]::UserObjects())"
} finally {
    if($browser){try{$browser.Dispose()}catch{}}
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process')
    [Environment]::SetEnvironmentVariable('DQIX_MODEL_LEGACY_WPF',$oldLegacyRenderer,'Process')
}
