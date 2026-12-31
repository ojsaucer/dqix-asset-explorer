[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run in a fresh powershell.exe -STA process.' }
$testRoot = Join-Path 'J:\' ('dqix-gpu-grid-swap-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($testRoot)
$oldCompileCache = $env:DQIX_COMPILE_CACHE
$env:DQIX_COMPILE_CACHE = Join-Path $testRoot 'compile-cache'
. (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Initialize-DqixSymbolsHelpers.ps1')
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
public static class DqixGpuGridSwapNativeProbe {
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process, uint flags);
    public static uint GdiObjects() { using (var p = Process.GetCurrentProcess()) return GetGuiResources(p.Handle, 0); }
    public static uint UserObjects() { using (var p = Process.GetCurrentProcess()) return GetGuiResources(p.Handle, 1); }
}
'@

$script:checks = 0
function Assert([bool]$condition, [string]$message) {
    if (!$condition) { throw "FAIL: $message" }
    $script:checks++
    Write-Host "PASS: $message"
}
function New-TestMesh([string]$name, [double]$offset) {
    $mesh = [DqixModelMesh]::new()
    $mesh.ModelName = $name
    $mesh.InstanceWorld = [Windows.Media.Media3D.Matrix3D]::Identity
    $points = [Windows.Media.Media3D.Point3D[]]@(
        [Windows.Media.Media3D.Point3D]::new(-0.8 + $offset, -0.6, 0),
        [Windows.Media.Media3D.Point3D]::new(0.8 + $offset, -0.6, 0),
        [Windows.Media.Media3D.Point3D]::new($offset, 0.8, 0))
    $part = [DqixModelPart]::new()
    $part.ModelName = $name; $part.HasFlatColor = $true; $part.FlatR = 64; $part.FlatG = 164; $part.FlatB = 212; $part.DoubleSided = $true
    foreach ($point in $points) { $part.Positions.Add($point) }
    $part.Indices.Add(0); $part.Indices.Add(1); $part.Indices.Add(2)
    $mesh.Parts.Add($part)
    $mesh.BindPositions = $points
    $mesh.InfluenceCount = [int[]]@(1, 1, 1)
    $mesh.InfluenceJoint = [int[]]::new(15)
    $mesh.InfluenceWeight = [double[]]::new(15)
    for ($vertex = 0; $vertex -lt 3; $vertex++) { $mesh.InfluenceWeight[$vertex * 5] = 1.0 }
    $mesh.JointNames.Add('root')
    $mesh.JointParent = [int[]]@(-1)
    $mesh.JointStaticAbove = [Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $mesh.JointRestLocal = [Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $mesh.JointInverseBind = [Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $mesh.JointHasMesh = [bool[]]@(true); $mesh.JointShapeCount = [int[]]@(1)
    $clip = [DqixModelClip]::new(); $clip.Name = 'move'; $clip.Duration = 1.0
    $track = [DqixModelJointTrack]::new(); $track.Joint = 0; $track.Times = [double[]]@(0.0, 0.5, 1.0)
    $moved = [Windows.Media.Media3D.Matrix3D]::new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0.25, 0, 0, 1)
    $track.Frames = [Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity, $moved, [Windows.Media.Media3D.Matrix3D]::Identity)
    $clip.Tracks.Add($track); $mesh.Clips.Add($clip)
    return $mesh
}
function Pump([int]$count = 2) { for ($i = 0; $i -lt $count; $i++) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 18 } }

$oldBackend = [Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND', 'Process')
$oldLegacyRenderer = [Environment]::GetEnvironmentVariable('DQIX_MODEL_LEGACY_WPF', 'Process')
$browser = $null
try {
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND', 'opengl', 'Process')
    [Environment]::SetEnvironmentVariable('DQIX_MODEL_LEGACY_WPF', '0', 'Process')
    $options = [DqixModelOptions]::new(); $options.Workspace = $testRoot; $options.CacheDirectory = 'cache'
    $options.CodeDirectory = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
    $helperNames = @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs')
    foreach ($name in $helperNames) {
        $path = Get-ChildItem -LiteralPath (Join-Path $options.CodeDirectory 'src\DqixDesktop') -Recurse -File -Filter $name |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Select-Object -First 1 -ExpandProperty FullName
        if (!$path) { throw "Model helper not found: $name" }
        $options.HelperHashes.Add($name, (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)
    }
    $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(), [Management.Automation.PSObject[]]@(), $testRoot, [string[]]@())
    $library.ModelOptions = $options
    $currentResultProperty = [DqixModelBrowser].GetProperty('CurrentResult', [Reflection.BindingFlags]'Instance,Public,NonPublic')
    $currentResultSetter = $currentResultProperty.GetSetMethod($true)
    $presentMethod = [DqixModelBrowser].GetMethod('PresentSoftware', [Reflection.BindingFlags]'Instance,NonPublic')
    $prepareAnimationMethod = [DqixModelBrowser].GetMethod('PrepareAnimation', [Reflection.BindingFlags]'Instance,NonPublic')
    $frameEventField = [DqixModelBrowser].GetField('FrameRendered', [Reflection.BindingFlags]'Instance,NonPublic')
    $gpuField = [DqixModelBrowser].GetField('gpuViewport', [Reflection.BindingFlags]'Instance,NonPublic')
    $animatingField = [DqixModelBrowser].GetField('animating', [Reflection.BindingFlags]'Instance,NonPublic')
    $frames = [hashtable]::Synchronized(@{ Count = 0; Backend = '' })
    $frameHandler = ([Action[DqixModelFrame, string, string]]{ param($frame, $backend, $reason) $frames['Count']++; $frames['Backend'] = $backend }.GetNewClosure())
    $startGdi = [DqixGpuGridSwapNativeProbe]::GdiObjects(); $startUser = [DqixGpuGridSwapNativeProbe]::UserObjects()
    for ($cycle = 0; $cycle -lt 20; $cycle++) {
        $browser = [DqixModelBrowser]::new($library, $options)
        $frameEventField.SetValue($browser, $frameHandler)
        $browser.SetExternalRenderSize(160, 120)
        $browser.SetGridFloorPlane([System.Numerics.Vector3]::Zero, [System.Numerics.Vector3]::UnitY, 1.0)
        $browser.GridFloorEnabled = $true
        for ($swap = 0; $swap -lt 5; $swap++) {
            # Match Jay's sequence: the outgoing preview is visibly animating when the
            # user chooses another monster, then its pending work is cancelled before
            # the incoming model is presented.
            if ($swap -gt 0) {
                $browser.PlayAnimation('move')
                Pump 2
                Assert ([bool]$animatingField.GetValue($browser)) "Swap $($cycle * 5 + $swap + 1): outgoing monster animation is active before selection"
                $browser.CancelPending()
                Assert (-not [bool]$animatingField.GetValue($browser)) "Swap $($cycle * 5 + $swap + 1): outgoing animation stopped when replacement selection began"
            }
            $mesh = New-TestMesh "cycle-$cycle-model-$swap" (($swap % 2) * 0.2 - 0.1)
            $result = [DqixModelResult]::new(); $result.Mesh = $mesh; $result.ContextId = $mesh.ModelName
            [void]$currentResultSetter.Invoke($browser, [object[]]@($result))
            [void]$presentMethod.Invoke($browser, [object[]]@($result))
            [void]$prepareAnimationMethod.Invoke($browser, [object[]]@())
            $browser.PlayAnimation('move')
            Pump 1
            Assert ($frames['Backend'] -like 'GPU*') "Swap $($cycle * 5 + $swap + 1): grid-enabled model frame used GPU"
            Assert ([bool]$animatingField.GetValue($browser)) "Swap $($cycle * 5 + $swap + 1): animation pump is active"
        }
        $gpuStatus = [string]$browser.GpuStatus
        Assert ($gpuStatus -match 'OpenGL|GPU') "Cycle $($cycle + 1): GPU renderer remained initialized ($gpuStatus)"
        $browser.Dispose()
        Assert ($null -eq $gpuField.GetValue($browser)) "Cycle $($cycle + 1): browser teardown released the GPU viewport"
        $browser = $null
    }
    Assert ($frames['Count'] -ge 100) '100 frames were presented through the real DqixModelBrowser WGL viewport'
    [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
    Write-Host "RESULT: $script:checks passed; 100 grid-enabled GPU model renders across 20 browser create/swap/teardown cycles; GDI $startGdi->$([DqixGpuGridSwapNativeProbe]::GdiObjects()); USER $startUser->$([DqixGpuGridSwapNativeProbe]::UserObjects())"
}
finally {
    if ($browser) { try { $browser.Dispose() } catch {} }
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND', $oldBackend, 'Process')
    [Environment]::SetEnvironmentVariable('DQIX_MODEL_LEGACY_WPF', $oldLegacyRenderer, 'Process')
    $env:DQIX_COMPILE_CACHE = $oldCompileCache
}
