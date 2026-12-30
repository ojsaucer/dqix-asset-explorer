<#
.SYNOPSIS
Measures real model animation playback frame timing and loop behaviour in an owned off-screen window.
.DESCRIPTION
Uses the prepared workspace checkpoint read-only and a temporary model cache under the test root.
The viewer window is shown off screen, never on the desktop. Records a compiled per-frame probe on
the model panel's FramePresented event, which fires once for each rendered frame, and copies the
animation source time at each frame. Reports display refresh, presented frames per second, frame interval mean,
median, p95 and p99, long frames, loop wraps, the frame interval at each loop wrap and any repeated
animation time. No ROM preparation or release build is run. Exit code 1 when no model with two or
more playable clips loads or fewer than two frames are presented.
#>
[CmdletBinding()]
param(
    [string]$CheckpointPath = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json',
    [string]$TestRoot,
    [double]$Seconds = 6,
    [int]$Runs = 1,
    [switch]$CompareBackends,
    [string]$ModelPattern = '',
    [string]$ClipName = '',
    [string]$OutJson = '',
    [int]$WindowWidth = 0,
    [int]$WindowHeight = 0,
    [string]$ModelCacheDirectory = '',
    [double]$MaxCpuLoadPercent = 25.0,
    [int]$CpuLoadAttempts = 5,
    [int]$CpuQuietWindowTimeoutMinutes = 15,
    [int]$CpuQuietWindowPollSeconds = 30,
    [switch]$FirstFrameOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){ throw 'Run with powershell.exe -STA.' }
function Get-CpuLoadPercent {
    try {
        $m = Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average
        if($m.Count -gt 0 -and $null -ne $m.Average){ return [Math]::Round([double]$m.Average, 1) }
    } catch { }
    return -1.0
}
function Get-FreePhysicalMemoryMB {
    try {
        $o = Get-CimInstance Win32_OperatingSystem
        return [Math]::Round([double]$o.FreePhysicalMemory / 1024.0, 0)
    } catch { return -1.0 }
}
function Set-MeasurementBackend([object]$Target,[string]$BackendName){
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    $checked = $Target.GetType().GetField('gpuModeChecked',$flags)
    $requested = $Target.GetType().GetField('gpuRequested',$flags)
    if(!$checked -or !$requested){ throw 'Could not set measurement-only renderer mode on ModelBrowser.' }
    $checked.SetValue($Target,$true)
    $requested.SetValue($Target,[string]::Equals($BackendName,'opengl',[StringComparison]::OrdinalIgnoreCase))
}
function Wait-ForCpuQuietWindow([double]$Threshold,[int]$Attempts,[int]$TimeoutMinutes,[int]$PollSeconds){
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $windows = New-Object 'System.Collections.Generic.List[object]'
    while($clock.Elapsed.TotalMinutes -lt $TimeoutMinutes){
        $windowChecks = New-Object 'System.Collections.Generic.List[double]'
        $accepted = -1.0
        for($tryIndex=0;$tryIndex -lt $Attempts;$tryIndex++){
            $value = Get-CpuLoadPercent
            $windowChecks.Add($value)
            if($value -ge 0 -and $value -lt $Threshold){ $accepted = $value; break }
            if($tryIndex + 1 -lt $Attempts){ Start-Sleep -Seconds 1 }
        }
        $windows.Add([pscustomobject]@{ Checks=@($windowChecks.ToArray()); Accepted=$accepted; ElapsedSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,1) })
        if($accepted -ge 0){ return [pscustomobject]@{ Accepted=$accepted; Checks=@($windowChecks.ToArray()); Windows=@($windows.ToArray()); WaitSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,1) } }
        if($clock.Elapsed.TotalMinutes -lt $TimeoutMinutes){ Start-Sleep -Seconds $PollSeconds }
    }
    $lastWindows = @($windows | Select-Object -Last 5 | ForEach-Object { $_.Checks -join ',' }) -join ';'
    throw ("CPU stayed at/above {0:0.#}% for {1} minutes; no quiet window found. Last windows={2}" -f $Threshold,$TimeoutMinutes,$lastWindows)
}
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
public sealed class DqixPlaybackProbe
{
    public readonly List<double> Times = new List<double>();
    public readonly List<double> Anims = new List<double>();
    public readonly List<double> Works = new List<double>();
    public readonly List<double> GpuRendererWorks = new List<double>();
    public readonly List<double> SoftwareRendererWorks = new List<double>();
    public readonly List<int> Frames = new List<int>();
    public readonly Action<double> Handler;
    readonly Stopwatch clock = new Stopwatch();
    readonly object browser;
    readonly PropertyInfo animProperty, frameProperty, gpuWorkProperty, softwareWorkProperty;
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    // Windows limits normal top-level windows to the desktop size (1300x740 on a 1280x720
    // screen). SetWindowPos with SWP_NOSENDCHANGING lets an off-screen measurement window reach
    // the requested 1920x1080 size while staying off-screen.
    public static bool ForceWindowSize(IntPtr hwnd, int width, int height)
    {
        return SetWindowPos(hwnd, IntPtr.Zero, -20000, -20000, width, height, 0x0400 | 0x0010 | 0x0004 | 0x0002);
    }
    public DqixPlaybackProbe(object target)
    {
        browser = target;
        animProperty = target.GetType().GetProperty("AnimationTime");
        frameProperty = target.GetType().GetProperty("AnimationFrame");
        gpuWorkProperty = target.GetType().GetProperty("LastGpuPipelineMilliseconds");
        softwareWorkProperty = target.GetType().GetProperty("LastSoftwareRasterMilliseconds");
        Handler = OnFrame;
    }
    public void Clear() { Times.Clear(); Anims.Clear(); Works.Clear(); Frames.Clear(); GpuRendererWorks.Clear(); SoftwareRendererWorks.Clear(); }
    public void Restart() { clock.Restart(); }
    public void Stop() { clock.Stop(); }
    void OnFrame(double work)
    {
        Times.Add(clock.Elapsed.TotalSeconds);
        Anims.Add(animProperty == null ? 0.0 : Convert.ToDouble(animProperty.GetValue(browser, null)));
        Frames.Add(frameProperty == null ? 0 : Convert.ToInt32(frameProperty.GetValue(browser, null)));
        Works.Add(work);
        GpuRendererWorks.Add(gpuWorkProperty == null ? 0.0 : Convert.ToDouble(gpuWorkProperty.GetValue(browser, null)));
        SoftwareRendererWorks.Add(softwareWorkProperty == null ? 0.0 : Convert.ToDouble(softwareWorkProperty.GetValue(browser, null)));
    }
}
'@
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot = $false
if(!$TestRoot){ $TestRoot = Get-DqixTestRoot 'pb'; $ownTestRoot = $true }
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$token = [Threading.CancellationToken]::None
$viewer = $null
function Pump([scriptblock]$Ready,[string]$Label,[int]$TimeoutSeconds = 120){
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){ return }
        if($clock.Elapsed.TotalSeconds -gt $TimeoutSeconds){ throw "Timed out: $Label" }
        Start-Sleep -Milliseconds 20
    } while($true)
}
$summary = $null
$scratchRoot = $null
try {
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $workspaceRoot = Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    if($checkpoint.PSObject.Properties['DataWorkspace'] -and $checkpoint.DataWorkspace){
        $recorded = [string]$checkpoint.DataWorkspace
        if(![IO.Path]::IsPathRooted($recorded)){ $recorded = Join-Path (Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))) $recorded }
        $workspaceRoot = $recorded
    }
    $scratchRoot = Join-Path $workspaceRoot ('VIEWER_USER_DATA\playback-measure-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($scratchRoot)
    $startup = & "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
    $library = $startup.Library
    if ($ModelCacheDirectory) {
        $modelCache = [IO.Path]::GetFullPath($ModelCacheDirectory)
        [void][IO.Directory]::CreateDirectory($modelCache)
    } else { $modelCache = "$scratchRoot\model-cache" }
    $library.ModelOptions.CacheDirectory = $modelCache
    [Windows.Forms.Application]::EnableVisualStyles()
    $viewer = [DqixTextureViewer]::new($library, "$scratchRoot\selections")
    $viewer.SuppressErrorDialogs = $true
    $viewer.AttachMaps($startup.Maps)
    $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $viewer.Location = [Drawing.Point]::new(-20000, -20000)
    $viewer.ShowInTaskbar = $false
    # Optional real-window size override; 0 keeps the shipping default (1350x850).
    if($WindowWidth -gt 0){ $viewer.Width = $WindowWidth }
    if($WindowHeight -gt 0){ $viewer.Height = $WindowHeight }
    $viewer.Show()
    [Windows.Forms.Application]::DoEvents()
    if($WindowWidth -gt 0 -or $WindowHeight -gt 0){
        $targetW = if($WindowWidth -gt 0){ $WindowWidth } else { $viewer.Width }
        $targetH = if($WindowHeight -gt 0){ $WindowHeight } else { $viewer.Height }
        $forced = [DqixPlaybackProbe]::ForceWindowSize($viewer.Handle, $targetW, $targetH)
        [Windows.Forms.Application]::DoEvents()
        Write-Host ("ForceWindowSize {0}x{1}: ok={2} actual={3}x{4} client={5}x{6}" -f $targetW, $targetH, $forced, $viewer.Width, $viewer.Height, $viewer.ClientSize.Width, $viewer.ClientSize.Height)
    }
    Pump { $viewer.ActiveSection -eq 'All Files' } 'startup section' 120
    $viewer.OpenModels()
    $browser = $viewer.ModelBrowser
    $backendModes = if($CompareBackends){ @('opengl','software') } elseif($env:DQIX_RENDER_BACKEND -eq 'opengl'){ @('opengl') } else { @('software') }
    if($CompareBackends){ Set-MeasurementBackend $browser $backendModes[0] }
    Pump { $browser.IndexReady } 'model index' 360
    Pump { !$browser.IsBusy -and $browser.ActiveWorkers -eq 0 } 'model index idle' 120

    $contexts = @($browser.Index.Contexts)
    $ordered = @()
    if($ModelPattern){
        $ordered = @($contexts | Where-Object { $_.Source -match $ModelPattern })
    } else {
        foreach($pattern in @('em1140\.nsbmd$','ev180000900\.nsbmd$','z061120\.nsbmd$','np028a\.nsbmd$')){
            $hit = @($contexts | Where-Object { $_.Source -match $pattern } | Select-Object -First 1)
            if($hit.Count -gt 0){ $ordered += $hit[0] }
        }
        # Real monster/event models are the ones most likely to carry several same-container clips.
        $ordered += @($contexts | Where-Object { $_.Source -match '\.nsbmd$' } | Select-Object -First 40)
    }
    $tried = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    $attempts = @()
    $chosen = $null
    $modelSelectionReadyMs = 0.0
    $modelLoadCacheHit = $false
    $probe = [DqixPlaybackProbe]::new($browser)
    $browser.add_FramePresented($probe.Handler)
    foreach($context in $ordered){
        if(!$tried.Add([string]$context.Id)){ continue }
        Write-Host ("Trying model: " + $context.Source)
        try {
            $cpuAtSelect = Get-CpuLoadPercent
            $loadClock = [Diagnostics.Stopwatch]::StartNew()
            $probe.Clear()
            $probe.Restart()
            $before = $browser.CurrentResult
            $browser.SelectContext($context.Id)
            if($null -ne $before -and [object]::ReferenceEquals($browser.CurrentResult, $before) -and !$browser.IsBusy){ $browser.StartPreview($false) }
            Pump { !$browser.IsBusy -and $null -ne $browser.CurrentResult -and -not [object]::ReferenceEquals($browser.CurrentResult, $before) } ('load ' + $context.Source) 180
            Pump { !$browser.IsBusy -and $browser.ActiveWorkers -eq 0 } 'load idle' 60
            $loadClock.Stop()
            $clips = @($browser.Clips)
            $maxDuration = 0.0
            foreach($c in $clips){ if($c.Duration -gt $maxDuration){ $maxDuration = $c.Duration } }
            $parts = $browser.CurrentResult.Mesh.Parts.Count
            $cpuAtResult = Get-CpuLoadPercent
            $attempts += [pscustomobject]@{ Source = $context.Source; Clips = $clips.Count; MaxDuration = $maxDuration; Parts = $parts; LoadToResultMs = [Math]::Round($loadClock.Elapsed.TotalMilliseconds, 3); CacheHit = [bool]$browser.CurrentResult.CacheHit; CpuAtSelectPercent = $cpuAtSelect; CpuAtResultPercent = $cpuAtResult }
            Write-Host ("  clips={0} parts={1} maxDuration={2:0.###}s" -f $clips.Count, $parts, $maxDuration)
            if(($clips.Count -ge 2 -or ($FirstFrameOnly -and $clips.Count -ge 1)) -and $maxDuration -gt 0.1 -and $parts -gt 0){ $chosen = $context; $modelSelectionReadyMs = $loadClock.Elapsed.TotalMilliseconds; $modelLoadCacheHit = [bool]$browser.CurrentResult.CacheHit; break }
        } catch {
            Write-Host ("  load failed: " + $_.Exception.Message)
            $attempts += [pscustomobject]@{ Source = $context.Source; Error = $_.Exception.Message }
        }
    }
    if(!$chosen){ throw 'No real model with two or more playable clips loaded.' }
    $measuredParts = $browser.CurrentResult.Mesh.Parts.Count
    $measuredTriangles = $browser.LastRenderedTriangles
    $clips = @($browser.Clips)
    Write-Host 'Clips:'
    foreach($c in $clips){ Write-Host ("  {0}: {1:0.###}s" -f $c.Name, $c.Duration) }
    $clip = $null
    if($ClipName){
        $clip = @($clips | Where-Object { $_.Name -eq $ClipName } | Select-Object -First 1)[0]
        if(!$clip){ throw ("Clip not found: " + $ClipName) }
    } else {
        # Pick a clip that loops at least twice in the measurement window when one exists.
        $loopable = @($clips | Where-Object { $_.Duration -gt 0.15 -and $_.Duration -le ($Seconds / 2.0) } | Sort-Object Duration -Descending)
        if($loopable.Count -gt 0){ $clip = $loopable[0] }
        else { $clip = @($clips | Where-Object { $_.Duration -gt 0 } | Sort-Object Duration | Select-Object -First 1)[0] }
        if(!$clip){ $clip = $clips[0] }
    }
    Write-Host ("Measured clip: {0} ({1:0.###}s)" -f $clip.Name, $clip.Duration)

    $phaseNames = @(
        'LastModelSelectionMilliseconds','LastModelFilterMilliseconds','LastModelWorkerQueueWaitMilliseconds',
        'LastModelLoadWorkMilliseconds','LastModelLoadUiDispatchMilliseconds',
        'LastGpuContextCreateMilliseconds','LastGpuShaderCompileLinkMilliseconds',
        'LastGpuSceneBuildMilliseconds','LastGpuSceneUpdateMilliseconds','LastGpuTextureUploadMilliseconds',
        'LastGpuGeometryUploadMilliseconds','LastGpuFrameSetupMilliseconds',
        'LastGpuDrawMilliseconds','LastGpuReadbackMilliseconds',
        'LastGpuReadbackCopyMilliseconds','LastGpuPixelCopyMilliseconds',
        'LastSoftwareRasterMilliseconds','LastSurfaceConversionMilliseconds',
        'LastSurfacePresentationMilliseconds'
    )
    $firstFrameBreakdown = [ordered]@{}
    foreach($phaseName in $phaseNames){
        $phaseProperty = $browser.GetType().GetProperty($phaseName)
        $firstFrameBreakdown[$phaseName] = if($phaseProperty){ [Math]::Round([double]$phaseProperty.GetValue($browser, $null), 3) } else { 0.0 }
    }
    if($FirstFrameOnly){
        $output = [ordered]@{
            Timestamp = (Get-Date).ToString('o')
            ModelSource = $chosen.Source
            ModelClipCount = $clips.Count
            Clip = if($ClipName){ $ClipName } else { '' }
            ModelCacheHit = $modelLoadCacheHit
            ModelLoadToResultMs = [Math]::Round($modelSelectionReadyMs, 3)
            CpuAtModelSelectPercent = $attempts[-1].CpuAtSelectPercent
            CpuAtModelReadyPercent = $attempts[-1].CpuAtResultPercent
            GpuStatus = $browser.GpuStatus
            LastGpuPipelineMilliseconds = $browser.LastGpuPipelineMilliseconds
            LastSoftwareRasterMilliseconds = $browser.LastSoftwareRasterMilliseconds
            FirstFrameBreakdownMs = $firstFrameBreakdown
        }
        $json = $output | ConvertTo-Json -Depth 6
        if($OutJson){ [IO.File]::WriteAllText($OutJson, $json, (New-Object System.Text.UTF8Encoding($false))) }
        Write-Host $json
        return
    }

    # The model surface paints only while the Models page is the active page.
    $viewer.NavigateTo('Models')
    Pump { $viewer.ActiveSection -eq 'Models' } 'Models page' 60
    Pump { !$browser.IsBusy -and $browser.ActiveWorkers -eq 0 } 'Models page idle' 60
    [Windows.Forms.Application]::DoEvents()
    $browser.PlayAnimation($clip.Name)
    Pump { $probe.Times.Count -gt 0 } 'first animation frame presented' 30
    $loadToFirstPresentedFrameMs = if ($probe.Times.Count -gt 0) { [Math]::Round($probe.Times[0] * 1000.0, 3) } else { -1.0 }
    $browser.PauseAnimation()
    $browser.StopAnimation()
    [Windows.Forms.Application]::DoEvents()
    Pump { $browser.AnimationTime -eq 0 } 'clip reset to frame 0' 30

    $surface = $browser.GetType().GetField('surface', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($browser)
    if($null -eq $surface){ throw 'Model surface control is missing.' }
    if(!$surface.IsHandleCreated -or !$surface.Visible -or $surface.ClientSize.Width -le 0 -or $surface.ClientSize.Height -le 0){ throw ('Model surface is not visible for measurement: handle=' + $surface.IsHandleCreated + ' visible=' + $surface.Visible + ' size=' + $surface.ClientSize.Width + 'x' + $surface.ClientSize.Height) }
    if($Runs -lt 1){ throw 'Runs must be at least 1.' }
    [Windows.Forms.Application]::DoEvents()
    $runSummaries = New-Object 'System.Collections.Generic.List[object]'
    $quietWindow = Wait-ForCpuQuietWindow $MaxCpuLoadPercent $CpuLoadAttempts $CpuQuietWindowTimeoutMinutes $CpuQuietWindowPollSeconds
    Write-Host ("CPU quiet window accepted after {0}s; checks={1}; accepted={2}%" -f $quietWindow.WaitSeconds,($quietWindow.Checks -join ','),$quietWindow.Accepted)
    $runIndex = 0
    $browser.PlayAnimation($clip.Name)
    foreach($backendMode in $backendModes){
      if($CompareBackends){ Set-MeasurementBackend $browser $backendMode }
      for($backendRunIndex = 1; $backendRunIndex -le $Runs; $backendRunIndex++){
        $runIndex++
        [Windows.Forms.Application]::DoEvents()
        $cpuLoadChecks = if($runIndex -eq 1){ @($quietWindow.Checks) } else { @((Get-CpuLoadPercent)) }
        $loadBefore = [double]$cpuLoadChecks[-1]
        $memBefore = Get-FreePhysicalMemoryMB
        $cpuCounter = $null
        $loadDuring = -1.0
        try {
            $cpuCounter = New-Object System.Diagnostics.PerformanceCounter('Processor','% Processor Time','_Total')
            [void]$cpuCounter.NextValue()
        } catch { $cpuCounter = $null }
        $probe.Clear()
        $probe.Restart()
        $sampleClock = [Diagnostics.Stopwatch]::StartNew()
        while($sampleClock.Elapsed.TotalSeconds -lt $Seconds){
            [Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 1
        }
        $sampleClock.Stop()
        $probe.Stop()
        if($null -ne $cpuCounter){
            try { $loadDuring = [Math]::Round([double]$cpuCounter.NextValue(), 1); $cpuCounter.Dispose() } catch { $loadDuring = -1.0 }
        }
        $loadAfter = Get-CpuLoadPercent
        $memAfter = Get-FreePhysicalMemoryMB
        [Windows.Forms.Application]::DoEvents()
        $samples = New-Object 'System.Collections.Generic.List[object]'
        for($si = 0; $si -lt $probe.Times.Count; $si++){
            $gpuRendererMs = [double]$probe.GpuRendererWorks[$si]
            $softwareRendererMs = [double]$probe.SoftwareRendererWorks[$si]
            $rendererMs = if($softwareRendererMs -gt 0){ $softwareRendererMs } else { $gpuRendererMs }
            $samples.Add([pscustomobject]@{ T = $probe.Times[$si]; Anim = $probe.Anims[$si]; Frame = $probe.Frames[$si]; WorkMs = $probe.Works[$si]; RendererMs = $rendererMs; GpuRendererMs = $gpuRendererMs; SoftwareRendererMs = $softwareRendererMs })
        }

        $gpuStatus = ''
        $gpuProp = $browser.GetType().GetProperty('GpuStatus')
        if($gpuProp){ try { $gpuStatus = [string]$gpuProp.GetValue($browser, $null) } catch { } }
        $renderBackendEnv = ''
        if($env:DQIX_RENDER_BACKEND){ $renderBackendEnv = [string]$env:DQIX_RENDER_BACKEND }
        $query = $browser.GetType().GetMethod('QueryDisplayRefreshHz', [Reflection.BindingFlags]'Static,NonPublic')
        $reportedHz = 60.0
        if($query){ $reportedHz = [double]$query.Invoke($null, @()) }
        $normalizedHz = [DqixPreviewTiming]::NormalizeDisplayRefreshHz($reportedHz)

        $count = $samples.Count
        if($count -lt 2){ throw ("Only {0} frame(s) were presented during measurement run {1}." -f $count, $runIndex) }
        $deltas = New-Object 'System.Collections.Generic.List[double]'
        $wraps = New-Object 'System.Collections.Generic.List[object]'
        $duplicates = 0
        for($i = 1; $i -lt $count; $i++){
            $dt = [double]$samples[$i].T - [double]$samples[$i-1].T
            $deltas.Add($dt)
            $previousAnim = [double]$samples[$i-1].Anim
            $currentAnim = [double]$samples[$i].Anim
            if([Math]::Abs($currentAnim - $previousAnim) -lt 1e-7){ $duplicates++ }
            if($currentAnim -lt $previousAnim - 0.01){
                # A loop wrap is a large source-time fall; small falls would be noise.
                if($previousAnim -gt 0.05){
                    $wraps.Add([pscustomobject]@{ AtSeconds = [double]$samples[$i].T; FromSeconds = $previousAnim; ToSeconds = $currentAnim; IntervalMs = $dt * 1000.0 })
                }
            }
        }
        $span = [double]$samples[$count-1].T - [double]$samples[0].T
        $fps = ($count - 1) / $span
        $sorted = @($deltas | Sort-Object)
        $mean = 0.0
        foreach($d in $deltas){ $mean += $d }
        $mean = $mean / $deltas.Count
        $variance = 0.0
        foreach($d in $deltas){ $variance += ($d - $mean) * ($d - $mean) }
        $stdev = [Math]::Sqrt($variance / [Math]::Max(1, $deltas.Count))
        $slotSeconds = 1.0 / $normalizedHz
        $longFrames = @($deltas | Where-Object { $_ -gt ($slotSeconds * 1.5) }).Count
        $overTwentyMs = @($deltas | Where-Object { $_ -gt 0.020 }).Count
        $loopIntervals = @($wraps | ForEach-Object { $_.IntervalMs })
        $p50 = $sorted[[int][Math]::Floor(($sorted.Count - 1) * 0.5)]
        $p95 = $sorted[[int][Math]::Floor(($sorted.Count - 1) * 0.95)]
        $p99 = $sorted[[int][Math]::Floor(($sorted.Count - 1) * 0.99)]
        $summary = [ordered]@{
            RunIndex = $runIndex
            BackendRunIndex = $backendRunIndex
            BackendMode = $backendMode
            Timestamp = (Get-Date).ToString('o')
            Checkpoint = $CheckpointPath
            ModelSource = $chosen.Source
            ModelClipCount = $clips.Count
            Clip = $clip.Name
            ClipDurationSeconds = $clip.Duration
            ModelCacheHit = $modelLoadCacheHit
            ModelLoadToResultMs = [Math]::Round($modelSelectionReadyMs, 3)
            LoadToFirstPresentedFrameMs = $loadToFirstPresentedFrameMs
            FirstFrameBreakdownMs = $firstFrameBreakdown
            Parts = $measuredParts
            Triangles = $measuredTriangles
            WindowWidth = $viewer.Width
            WindowHeight = $viewer.Height
            WindowClientWidth = $viewer.ClientSize.Width
            WindowClientHeight = $viewer.ClientSize.Height
            SurfaceWidth = $surface.ClientSize.Width
            SurfaceHeight = $surface.ClientSize.Height
            RenderBackendEnv = $renderBackendEnv
            GpuStatus = $gpuStatus
            ReportedDisplayHz = $reportedHz
            NormalizedDisplayHz = $normalizedHz
            MeasuredSeconds = $span
            FramesPresented = $count
            Fps = [Math]::Round($fps, 2)
            FrameIntervalMeanMs = [Math]::Round($mean * 1000.0, 3)
            FrameIntervalMedianMs = [Math]::Round($p50 * 1000.0, 3)
            FrameIntervalP95Ms = [Math]::Round($p95 * 1000.0, 3)
            FrameIntervalP99Ms = [Math]::Round($p99 * 1000.0, 3)
            FrameIntervalMinMs = [Math]::Round($sorted[0] * 1000.0, 3)
            FrameIntervalMaxMs = [Math]::Round($sorted[$sorted.Count - 1] * 1000.0, 3)
            FrameIntervalStdevMs = [Math]::Round($stdev * 1000.0, 3)
            RenderWorkMeanMs = [Math]::Round((($samples | ForEach-Object { [double]$_.WorkMs } | Measure-Object -Average).Average), 3)
            RenderWorkMaxMs = [Math]::Round((($samples | ForEach-Object { [double]$_.WorkMs } | Measure-Object -Maximum).Maximum), 3)
            RendererWorkMeanMs = [Math]::Round((($samples | ForEach-Object { [double]$_.RendererMs } | Measure-Object -Average).Average), 3)
            RendererWorkMaxMs = [Math]::Round((($samples | ForEach-Object { [double]$_.RendererMs } | Measure-Object -Maximum).Maximum), 3)
            GpuRendererWorkMeanMs = [Math]::Round((($samples | ForEach-Object { [double]$_.GpuRendererMs } | Measure-Object -Average).Average), 3)
            SoftwareRendererWorkMeanMs = [Math]::Round((($samples | ForEach-Object { [double]$_.SoftwareRendererMs } | Measure-Object -Average).Average), 3)
            CpuLoadBeforePercent = $loadBefore
            CpuLoadChecksPercent = @($cpuLoadChecks)
            CpuQuietWindowWaitSeconds = $quietWindow.WaitSeconds
            CpuQuietWindowChecksPercent = @($quietWindow.Checks)
            CpuLoadDuringPercent = $loadDuring
            CpuLoadAfterPercent = $loadAfter
            FreePhysicalMemoryMBBefore = $memBefore
            FreePhysicalMemoryMBAfter = $memAfter
            DisplaySlotMs = [Math]::Round($slotSeconds * 1000.0, 3)
            LongFramesOver1_5Slots = $longFrames
            FramesOver20Ms = $overTwentyMs
            LoopWraps = $wraps.Count
            LoopWrapIntervalsMs = @($loopIntervals | ForEach-Object { [Math]::Round($_, 3) })
            RepeatedAnimationTimes = $duplicates
            ModelAttempts = @($attempts)
        }
        $runSummaries.Add([pscustomobject]$summary)
        Write-Host ("Run {0}/{1} {2}: fps={3} medianMs={4} p95Ms={5} p99Ms={6} callbackMeanMs={7} rendererMeanMs={8} cpuBefore/during/after={9}/{10}/{11}%" -f $runIndex, ($Runs * $backendModes.Count), $backendMode, $summary.Fps, $summary.FrameIntervalMedianMs, $summary.FrameIntervalP95Ms, $summary.FrameIntervalP99Ms, $summary.RenderWorkMeanMs, $summary.RendererWorkMeanMs, $summary.CpuLoadBeforePercent, $summary.CpuLoadDuringPercent, $summary.CpuLoadAfterPercent)
      }
    }
    $browser.PauseAnimation()
    $browser.StopAnimation()
    [Windows.Forms.Application]::DoEvents()
    $browser.remove_FramePresented($probe.Handler)
    $aggregate = [ordered]@{}
    if($Runs -gt 1){
        foreach($backendMode in $backendModes){
            $backendRuns = @($runSummaries | Where-Object { $_.BackendMode -eq $backendMode })
            $backendAggregate = [ordered]@{}
            foreach($metric in @('Fps','FrameIntervalMeanMs','FrameIntervalMedianMs','FrameIntervalP95Ms','FrameIntervalP99Ms','FrameIntervalMaxMs','RenderWorkMeanMs','RendererWorkMeanMs','RendererWorkMaxMs','CpuLoadBeforePercent','CpuLoadDuringPercent','CpuLoadAfterPercent')){
                $values = @($backendRuns | ForEach-Object { [double]$_.$metric } | Sort-Object)
                $n = $values.Count
                $median = if($n % 2 -eq 1){ $values[($n - 1) / 2] } else { ($values[$n / 2 - 1] + $values[$n / 2]) / 2.0 }
                $backendAggregate[$metric] = [ordered]@{
                    Median = [Math]::Round($median, 3)
                    Min = [Math]::Round($values[0], 3)
                    Max = [Math]::Round($values[$n - 1], 3)
                    Spread = [Math]::Round($values[$n - 1] - $values[0], 3)
                    Values = @($values | ForEach-Object { [Math]::Round($_, 3) })
                }
            }
            $aggregate[$backendMode] = $backendAggregate
        }
    }
    $summary = $runSummaries[0]
    if($Runs -gt 1 -or $CompareBackends){
        $output = [ordered]@{
            Timestamp = (Get-Date).ToString('o')
            Checkpoint = $CheckpointPath
            ModelSource = $chosen.Source
            ModelClipCount = $clips.Count
            Clip = $clip.Name
            ClipDurationSeconds = $clip.Duration
            Parts = $measuredParts
            Triangles = $measuredTriangles
            WindowWidth = $viewer.Width
            WindowHeight = $viewer.Height
            WindowClientWidth = $viewer.ClientSize.Width
            WindowClientHeight = $viewer.ClientSize.Height
            SurfaceWidth = $surface.ClientSize.Width
            SurfaceHeight = $surface.ClientSize.Height
            RenderBackendEnv = $runSummaries[0].RenderBackendEnv
            GpuStatus = $runSummaries[0].GpuStatus
            ReportedDisplayHz = $runSummaries[0].ReportedDisplayHz
            NormalizedDisplayHz = $runSummaries[0].NormalizedDisplayHz
            Runs = $Runs
            Aggregate = $aggregate
            RunSummaries = $runSummaries.ToArray()
        }
    } else { $output = $summary }
    $json = $output | ConvertTo-Json -Depth 8
    if($OutJson){ [IO.File]::WriteAllText($OutJson, $json, (New-Object System.Text.UTF8Encoding($false))) }
    [IO.File]::WriteAllText("$run\playback.json", $json, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host '--- summary ---'
    Write-Host $json
    if($Runs -gt 1 -or $CompareBackends){ Write-Host ("RESULT totalRuns={0}; per-backend aggregate is in JSON" -f $runSummaries.Count) }
    else { Write-Host ("RESULT fps={0} medianMs={1} p95Ms={2} p99Ms={3} maxMs={4} wraps={5} repeatedTimes={6}" -f $summary.Fps, $summary.FrameIntervalMedianMs, $summary.FrameIntervalP95Ms, $summary.FrameIntervalP99Ms, $summary.FrameIntervalMaxMs, $summary.LoopWraps, $summary.RepeatedAnimationTimes) }
} finally {
    try { if($viewer -and !$viewer.IsDisposed){ $viewer.Close(); $viewer.Dispose() } } catch { }
    # Remove only the scratch folder this run created under the workspace user data.
    if($scratchRoot -and (Split-Path -Leaf $scratchRoot) -like 'playback-measure-*'){
        try { if([IO.Directory]::Exists($scratchRoot)){ [IO.Directory]::Delete($scratchRoot, $true) } } catch { }
    }
    if($ownTestRoot){ Clear-DqixTestRun -Path $TestRoot -Quiet }
}
