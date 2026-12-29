<#
.SYNOPSIS
  Repeatable baseline benchmark for the DQIX Asset Explorer software renderer (Phase A) and
  offscreen OpenGL comparison (Phase B first slice).

.DESCRIPTION
  Loads real prepared-workspace assets through the existing verified loader
  (Initialize-DqixViewerStartup.ps1 + DqixModelResources + DqixAreaScenes), measures every
  stage of the existing software path (model decode, cached switch, texture decode, scene
  assembly, animation evaluation, rasterization, bitmap conversion, allocations per frame,
  frame-time percentiles, peak working set), saves the final software frame as PNG, and for
  each model exports the verified mesh to a neutral .dqixscene file and renders it offscreen
  with the OpenGL backend through tools/DqixRenderBench. Writes baseline.json + baseline.md
  into the evidence directory; no game data is written into the repository.

  Run with Windows PowerShell 5.1 in an STA process:
    powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixRenderingBaseline.ps1

  Nothing here is an interactive-window measurement: "FPS" is the headless render-loop rate
  (animation evaluation + software rasterization + bitmap copy), with no display VSync or
  compositor. Real window presentation and interactive camera response are not measured.
#>
[CmdletBinding()]
param(
    [string]$CheckpointPath = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json',
    [string]$EvidenceDirectory = '',
    [int]$ModelFrames = 120,
    [int]$MapFrames = 30,
    [int]$Width = 256,
    [int]$Height = 192,
    [string]$DotnetPath = '',
    [string]$GpuProbeDll = '',
    [switch]$SkipMaps,
    [switch]$SkipModels,
    [switch]$SkipGpu,
    [string]$Category = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName WindowsFormsIntegration
Add-Type -AssemblyName System.Core

$scriptRoot = $PSScriptRoot
$repoRoot = Split-Path -Parent $scriptRoot
if ([String]::IsNullOrWhiteSpace($EvidenceDirectory)) {
    $stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
    $EvidenceDirectory = Join-Path ([IO.Path]::GetTempPath()) ("dqix-agent2-rendering-baseline-$stamp")
}
[void][IO.Directory]::CreateDirectory($EvidenceDirectory)
foreach ($sub in @('scenes', 'gpu', 'software', 'samples', 'logs')) { [void][IO.Directory]::CreateDirectory((Join-Path $EvidenceDirectory $sub)) }

# ---------------------------------------------------------------------------------------------
# Benchmark asset picks (workspace-relative resource id + source match). The script prints the
# resolved context id (SHA-256) and source for every pick into baseline.json.
# ---------------------------------------------------------------------------------------------
$ModelPicks = @(
    @{ Category = 'simple-static-model'; Match = 'chara_sub\\box\.chr > box\.nsbmd$'; PickBasis = 'Zero animation clips; smallest real model context' },
    @{ Category = 'complex-textured-model'; Match = 'chara_sub\\e001\.chr > e001\.nsbmd$'; PickBasis = 'Most triangles (596) among probed textured model candidates; 6 parts, 8 material tracks, 1 clip' },
    @{ Category = 'animated-monster'; Match = 'enemy\\z077a_e1\.chr > z077a_e1\.nsbmd$'; PickBasis = 'Standalone enemy model with a skeletal clip and colour tracks' },
    @{ Category = 'equipment-model'; Match = 'chara_pc\.gp2 > p_w024\.nsbmd$'; PickBasis = 'Proven player equipment model (Rusty Sword, chara_pc.gp2)' },
    @{ Category = 'skeletal-animation-reference'; Match = 'enemy\\z077a_e0\.chr > z077a_e0\.nsbmd$'; PickBasis = 'Enemy model with one skeletal clip, no material or pattern tracks, and a usable skeleton (20 joints, 32 triangles, 3 parts); clean pose reference for GPU skeletal skinning' },
    @{ Category = 'material-animation-model'; Match = 'effect\\b018010\.chr > b018010\.nsbmd$'; PickBasis = 'Effect model with 18 BTA0 material tracks and a pattern (BTP0) clip' },
    @{ Category = 'known-problematic-edge-on-plane'; Match = 'M09\.amdj > M09M00DD\.nsbmd > decoded\.nsbmd$'; PickBasis = 'Model index ordinal 4790; matches the edge-on door plane described in DqixModelRaster.cs (turned-yaw fallback is verified at run time)' },
    @{ Category = 'known-problematic-collapsed-rest'; Match = 'effect\\ev145000000\.chr > ev145000000\.nsbmd$'; PickBasis = 'Model index ordinal 1237; candidate for the collapsed-rest-triangle case described in DqixModelRaster.cs' },
    @{ Category = 'known-problematic-sparse-subpixel'; Match = 'E01M06\.amdj > E01M0602\.nsbmd > decoded\.nsbmd$'; PickBasis = 'Model index ordinal 3598; candidate for the sparse sub-pixel case described in DqixModelRaster.cs' },
    @{ Category = 'known-problematic-no-standalone-geometry'; Match = 'enemy\\b022a_c\.chr > b022a_c\.nsbmd$'; PickBasis = 'Enemy model whose load is refused with Empty geometry; expected refusal case, not a render'; ExpectRefusal = $true }
)
$MapPicks = @(
    @{ Category = 'small-interior-map'; Area = 'B01M05'; PickBasis = 'Smallest probed area with complete data (21 states, 9 instances, 636 triangles)' },
    @{ Category = 'ordinary-exterior-map'; Area = 'Z01M01'; PickBasis = 'Mid-size area with time-of-day pattern (5 pattern + 5 colour tracks, 73 states, 968 triangles)' },
    @{ Category = 'large-complex-environment'; Area = 'D04M02'; PickBasis = 'Largest probed area by states and instances (327 states, 39 instances, 4,445 triangles, 14 colour tracks)' },
    @{ Category = 'known-problematic-map-pattern-uv-colour-tracks'; Area = 'S03'; PickBasis = 'Gate area with pattern, UV and colour tracks (54 states, 974 triangles)' },
    @{ Category = 'known-problematic-map-cross-area-texture'; Area = 'Z05M01'; PickBasis = 'Gate area whose 18 BMDJ scripts share placement keys and bind cross-area textures (66 states, 1,018 triangles)' },
    @{ Category = 'known-problematic-map-unique-texture'; Area = 'B07M07'; PickBasis = 'Gate area bound by the unique exact-name texture carrier rule (31 states, 916 triangles)' },
    @{ Category = 'known-problematic-map-large-pattern-interior'; Area = 'F02'; PickBasis = 'Large interior with animated pattern and UV tracks (304 states, 27 instances, 5,096 triangles)' }
)

$commit = ''
$worktreeDirty = $false
try {
    Push-Location $repoRoot
    $commit = (& git rev-parse HEAD 2>$null | Select-Object -First 1)
    $dirtyLines = @(& git status --porcelain 2>$null)
    $worktreeDirty = ($dirtyLines.Count -gt 0)
} catch { $commit = '' } finally { Pop-Location }

if ([String]::IsNullOrWhiteSpace($GpuProbeDll)) { $GpuProbeDll = Join-Path $repoRoot 'tools\DqixRenderBench\bin\Release\net10.0\DqixRenderBench.dll' }
if ([String]::IsNullOrWhiteSpace($DotnetPath)) {
    $candidates = @('C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe')
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { $candidates += $cmd.Source }
    foreach ($c in $candidates) { if ($c -and (Test-Path -LiteralPath $c -PathType Leaf)) { $DotnetPath = $c; break } }
}
$gpuAvailable = (!$SkipGpu) -and (Test-Path -LiteralPath $GpuProbeDll -PathType Leaf) -and !([String]::IsNullOrWhiteSpace($DotnetPath))
if (!$SkipGpu -and !$gpuAvailable) { Write-Host "WARNING: GPU probe unavailable (dll=$GpuProbeDll dotnet=$DotnetPath); GPU columns will be skipped." }

function Get-Percentile {
    param([double[]]$Sorted, [double]$Fraction)
    if ($null -eq $Sorted -or $Sorted.Count -eq 0) { return 0.0 }
    $index = [int][Math]::Floor(($Sorted.Count - 1) * $Fraction)
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $Sorted.Count) { $index = $Sorted.Count - 1 }
    return [double]$Sorted[$index]
}
function Get-SortedCopy {
    param([double[]]$Values)
    $copy = [double[]]$Values.Clone()
    [Array]::Sort($copy)
    return $copy
}
function Get-Stats {
    param([double[]]$Values)
    $sorted = Get-SortedCopy $Values
    $mean = 0.0
    if ($sorted.Count -gt 0) { foreach ($v in $sorted) { $mean += $v }; $mean = $mean / $sorted.Count }
    return [ordered]@{
        samples = $sorted.Count
        meanMs = [Math]::Round($mean, 4)
        p50Ms = [Math]::Round((Get-Percentile $sorted 0.50), 4)
        p95Ms = [Math]::Round((Get-Percentile $sorted 0.95), 4)
        p99Ms = [Math]::Round((Get-Percentile $sorted 0.99), 4)
        maxMs = if ($sorted.Count -gt 0) { [Math]::Round($sorted[$sorted.Count - 1], 4) } else { 0.0 }
    }
}
function Compare-PngPair {
    param([string]$SoftwarePng, [string]$GpuPng, [int]$W, [int]$H)
    $a = [Drawing.Bitmap]::new($SoftwarePng)
    $b = [Drawing.Bitmap]::new($GpuPng)
    try {
        if ($a.Width -ne $W -or $a.Height -ne $H -or $b.Width -ne $W -or $b.Height -ne $H) { throw 'PNG dimensions differ from the render size.' }
        $diff = 0; $sum = [long]0; $softBg = 0; $gpuBg = 0
        for ($y = 0; $y -lt $H; $y++) {
            for ($x = 0; $x -lt $W; $x++) {
                $ca = $a.GetPixel($x, $y); $cb = $b.GetPixel($x, $y)
                if ($ca.R -eq 28 -and $ca.G -eq 32 -and $ca.B -eq 42) { $softBg++ }
                if ($cb.R -eq 28 -and $cb.G -eq 32 -and $cb.B -eq 42) { $gpuBg++ }
                $d = [Math]::Abs([int]$ca.R - [int]$cb.R) + [Math]::Abs([int]$ca.G - [int]$cb.G) + [Math]::Abs([int]$ca.B - [int]$cb.B)
                if ($d -gt 0) { $diff++ }
                $sum += $d
            }
        }
        $total = $W * $H
        return [ordered]@{
            width = $W; height = $H; pixels = $total
            differingPixels = $diff
            exactMatchFraction = [Math]::Round(1.0 - ($diff / [double]$total), 5)
            meanAbsChannelDiff = [Math]::Round($sum / (3.0 * $total), 4)
            softwareBackgroundFraction = [Math]::Round($softBg / [double]$total, 4)
            gpuBackgroundFraction = [Math]::Round($gpuBg / [double]$total, 4)
        }
    } finally { $a.Dispose(); $b.Dispose() }
}

function Format-Vector($p) {
    $inv = [Globalization.CultureInfo]::InvariantCulture
    return (([double]$p.X).ToString('R', $inv) + ',' + ([double]$p.Y).ToString('R', $inv) + ',' + ([double]$p.Z).ToString('R', $inv))
}
function Format-Number([double]$v) { return $v.ToString('R', [Globalization.CultureInfo]::InvariantCulture) }
function Get-CameraArgs($camera) {
    return @('--cam-pos', (Format-Vector $camera.Position), '--cam-target', (Format-Vector $camera.Center),
        '--cam-fov', (Format-Number $camera.FieldOfView), '--cam-near', (Format-Number $camera.Near), '--cam-far', (Format-Number $camera.Far))
}
$gate = $null
try { $gate = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json } catch { throw "Checkpoint not readable: $CheckpointPath ($($_.Exception.Message))" }
$dataWorkspace = Split-Path -Parent (Split-Path -Parent $CheckpointPath)
$E = $EvidenceDirectory
$startedUtc = [DateTime]::UtcNow

# Hardware
$gpuNames = @()
$cpuName = ''
$ramGb = 0.0
try { $gpuNames = @(Get-CimInstance Win32_VideoController -ErrorAction Stop | ForEach-Object { $_.Name }) } catch { }
try { $cpuName = [string](Get-CimInstance Win32_Processor -ErrorAction Stop | Select-Object -First 1).Name } catch { }
try { $ramGb = [Math]::Round(((Get-CimInstance Win32_ComputerSystem -ErrorAction Stop).TotalPhysicalMemory / 1GB), 2) } catch { }
$hostStage = [ordered]@{
    capturedAtUtc = $startedUtc.ToString('o')
    hostName = $env:COMPUTERNAME
    os = [Environment]::OSVersion.VersionString
    cpu = $cpuName.Trim()
    ramGb = $ramGb
    gpuAdapters = $gpuNames
    powershell = $PSVersionTable.PSVersion.ToString()
    dotnet = $DotnetPath
    checkpointPath = $CheckpointPath
    checkpointRomSha256 = if ($gate -and $gate.PSObject.Properties['RomSha256']) { [string]$gate.RomSha256 } else { '' }
    repository = [ordered]@{ commit = $commit; worktreeDirty = $worktreeDirty; baselineCommit = 'b244752e51c4ced8ca4ec985c31119f732d3844b' }
    renderResolution = [ordered]@{ width = $Width; height = $Height }
    modelFrames = $ModelFrames
    mapFrames = $MapFrames
}

# Private scratch inside the prepared workspace for the startup and model caches (same pattern as
# the existing measurement scripts). Only this script's own scratch folder is deleted in finally.
$scratch = Join-Path $dataWorkspace ('VIEWER_USER_DATA\agent2-gpu-bench-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$cache = Join-Path $scratch 'startup-cache'
$modelCache = Join-Path $scratch 'model-cache'
# Short, reusable compile cache outside the workspace: Add-Type names its temporary helper assembly
# after this path, so it must stay short (a workspace scratch path exceeds the Windows path limit).
$env:DQIX_COMPILE_CACHE = Join-Path ([IO.Path]::GetTempPath()) 'dqix-agent2-render-compile-cache'
$token = [Threading.CancellationToken]::None
$progress = [hashtable]::Synchronized(@{ Phase = ''; Notice = '' })
$clock = [Diagnostics.Stopwatch]::new()
$failures = [System.Collections.Generic.List[string]]::new()
$modelResults = [System.Collections.Generic.List[object]]::new()
$mapResults = [System.Collections.Generic.List[object]]::new()
$startupInfo = [ordered]@{}
$peakProcess = [Diagnostics.Process]::GetCurrentProcess()

try {
    # --- Startup + model index -----------------------------------------------------------------
    $clock.Restart()
    $startup = & "$repoRoot\scripts\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory $cache -ProgressState $progress -CancellationToken $token
    $startupSeconds = $clock.Elapsed.TotalSeconds
    $library = $startup.Library
    $library.ModelOptions.CacheDirectory = $modelCache
    $resources = [DqixModelResources]::new($library, $library.ModelOptions)
    $clock.Restart()
    $index = $resources.BuildIndex($token, $null)
    $indexSeconds = $clock.Elapsed.TotalSeconds
    $startupInfo = [ordered]@{
        startupSeconds = [Math]::Round($startupSeconds, 2)
        cacheState = [string]$startup.CacheState
        libraryItems = $library.Items.Count
        indexSeconds = [Math]::Round($indexSeconds, 2)
        indexContexts = $index.Contexts.Count
    }
    Write-Host ("STARTUP seconds={0:0.0} cacheState={1} items={2}; INDEX seconds={3:0.0} contexts={4}" -f $startupSeconds, $startup.CacheState, $library.Items.Count, $indexSeconds, $index.Contexts.Count)

    # Adapter compiled inside this .NET Framework process against the existing helper assembly.
    $helperAsm = [DqixModelRasterizer].Assembly.Location
    if ([String]::IsNullOrWhiteSpace($helperAsm)) { throw 'Helper assembly has no file location; cannot compile the contract adapter.' }
    Add-Type -Path (Join-Path $repoRoot 'tools\DqixRenderBench\adapter\DqixRenderSceneAdapter.cs') -ReferencedAssemblies @($helperAsm, 'System.Drawing', 'PresentationCore', 'WindowsBase', 'System.Core')

    [AppDomain]::MonitoringIsEnabled = $true
    $aspect = $Width / [double]$Height

    # --- Models -------------------------------------------------------------------------------
    if (!$SkipModels) {
    $selectedModelPicks = if ([String]::IsNullOrWhiteSpace($Category)) { $ModelPicks } else { @($ModelPicks | Where-Object { $_.Category -eq $Category }) }
    foreach ($pick in $selectedModelPicks) {
        $category = $pick.Category
        $entry = [ordered]@{
            category = $category
            status = 'pending'
            pickBasis = $pick.PickBasis
            resourceId = ''
            source = ''
            sourceSha256 = ''
            nativeSha256 = ''
            expectedRefusal = [bool]($pick.ContainsKey('ExpectRefusal') -and $pick.ExpectRefusal)
        }
        Write-Host ("MODEL {0} ..." -f $category)
        try {
            $ctx = @($index.Contexts | Where-Object { $_.Source -match $pick.Match }) | Select-Object -First 1
            if (!$ctx) { throw ("No model context matches {0}" -f $pick.Match) }
            $entry.resourceId = [string]$ctx.Id
            $entry.source = [string]$ctx.Source
            $entry.sourceSha256 = [string]$ctx.SourceSHA256
            $entry.nativeSha256 = [string]$ctx.NativeSHA256

            $clock.Restart()
            $result = $null
            $loadError = ''
            try { $result = $resources.Load($ctx, $false, $token, $null) } catch { $loadError = $_.Exception.Message }
            $coldLoadMs = $clock.Elapsed.TotalMilliseconds
            if ($null -eq $result) {
                $entry.modelDecodeLoadMsCold = [Math]::Round($coldLoadMs, 2)
                if ($entry.expectedRefusal) {
                    $entry.status = 'expected-refusal'
                    $entry.refusalMessage = $loadError
                    Write-Host ("  expected refusal: {0}" -f $loadError)
                    $modelResults.Add($entry)
                    continue
                }
                throw ("Model load failed: {0}" -f $loadError)
            }
            if ($entry.expectedRefusal) { throw ("Expected a refusal but the model loaded: {0}" -f $ctx.Source) }
            $entry.modelDecodeLoadMsCold = [Math]::Round($coldLoadMs, 2)
            $entry.disposition = [string]$result.Disposition

            $clock.Restart()
            $cachedResult = $resources.Load($ctx, $false, $token, $null)
            $cachedLoadMs = $clock.Elapsed.TotalMilliseconds
            $entry.cachedLoadMs = [Math]::Round($cachedLoadMs, 2)
            $entry.cachedLoadHit = [bool]$cachedResult.CacheHit
            if ($cachedResult.Mesh.Parts.Count -ne $result.Mesh.Parts.Count) { throw 'Cached load returned a different part count.' }

            $mesh = $result.Mesh
            $entry.parts = $mesh.Parts.Count
            $entry.triangles = [int]$mesh.Triangles
            $entry.texturedMaterials = [int]$result.TexturedMaterials
            $entry.flatColorMaterials = [int]$result.FlatColorMaterials
            $entry.skeletalClips = $mesh.Clips.Count
            $entry.materialTracks = $mesh.MaterialTracks.Count
            $entry.patternClips = $mesh.PatternClips.Count

            # Texture decode (unique resolved texture files, cold in-memory decode from disk).
            $textureCache = @{}
            $textureBytes = [long]0
            $textureFailures = 0
            $clock.Restart()
            foreach ($part in $mesh.Parts) {
                if ($part.HasFlatColor -or [String]::IsNullOrEmpty($part.TexturePath)) { continue }
                if ($textureCache.ContainsKey($part.TexturePath)) { continue }
                if (!(Test-Path -LiteralPath $part.TexturePath -PathType Leaf)) { $textureFailures++; continue }
                try {
                    $tex = [DqixModelTexture]::FromFile($part.TexturePath)
                    $textureCache[$part.TexturePath] = $tex
                    $textureBytes += [long]($tex.Width * $tex.Height * 4)
                } catch { $textureFailures++ }
            }
            $textureDecodeMs = $clock.Elapsed.TotalMilliseconds
            $entry.textureDecodeMs = [Math]::Round($textureDecodeMs, 2)
            $entry.textureCount = $textureCache.Count
            $entry.textureDecodeFailures = $textureFailures
            $entry.textureRgbaBytes = $textureBytes
            $resolver = [Func[DqixModelPart, DqixModelTexture]]{
                param($p)
                if ($p.TexturePath -and $textureCache.ContainsKey($p.TexturePath)) { return [DqixModelTexture]$textureCache[$p.TexturePath] }
                return $null
            }

            # Scene assembly: camera fit, raster options, resolver and initial pose/material state.
            $clock.Restart()
            $center = [Windows.Media.Media3D.Point3D]::new(0, 0, 0)
            $radius = 0.0
            [DqixModelCameraBounds]::Fit($mesh, [ref]$center, [ref]$radius)
            $camera = [DqixModelCamera]::new()
            $camera.Center = $center; $camera.Radius = $radius; $camera.Reset($aspect)
            $options = [DqixModelRasterOptions]::new()
            $options.TwoSided = $false
            $options.HonorDoubleSided = $true
            $options.FallbackTwoSidedWhenBlank = $true
            $options.FallbackIgnoreAlphaWhenBlank = $true
            $options.FallbackTurnedYawWhenBlank = $true
            if ($mesh.MaterialTracks.Count -gt 0 -or $mesh.PatternClips.Count -gt 0) { [DqixModelSkin]::ApplyMaterialAnimation($mesh, 0) }
            $entry.boundsRadius = [Math]::Round($radius, 4)
            $entry.sceneAssemblyMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 3)

            # Contract export (verified mesh -> neutral .dqixscene) for the offscreen GPU probe.
            $posesFile = $null
            if ($gpuAvailable) {
                $scenePath = Join-Path $E ("scenes\{0}.dqixscene" -f $category)
                $exportStats = [DqixExportStats]::new()
                $clock.Restart()
                $null = [DqixRenderSceneAdapter]::ExportScene($mesh, [string]$ctx.Id, [IO.Path]::GetFileName(($ctx.Source -split ' > ')[-1]), [string]$ctx.Source, [string]$ctx.SourceSHA256, $commit, $resolver, $scenePath, $exportStats)
                $entry.gpuSceneExportMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 2)
                $entry.gpuSceneExport = [ordered]@{
                    file = $scenePath; bytes = (Get-Item -LiteralPath $scenePath).Length
                    parts = $exportStats.ExportedParts; vertices = $exportStats.Vertices; triangles = $exportStats.Triangles
                    materials = $exportStats.Materials; textures = $exportStats.Textures
                    texturedParts = $exportStats.Textured; flatParts = $exportStats.Flat; missingTextureParts = $exportStats.Missing
                    hiddenParts = $exportStats.Hidden; skippedDegenerateParts = $exportStats.SkippedDegenerate
                    skinned = $exportStats.Skinned; joints = $exportStats.Joints; skinnedParts = $exportStats.SkinnedParts; skinnedVertices = $exportStats.SkinnedVertices
                }
                if ($exportStats.Skinned) {
                    # Per-frame bone matrices with the same clip-0, 60 fps, smooth timing as the software loop.
                    $posesFile = Join-Path $E ("scenes\{0}.dqixposes" -f $category)
                    $clock.Restart()
                    $poseJoints = [DqixRenderSceneAdapter]::ExportPoses($mesh, $ModelFrames, $posesFile)
                    $entry.gpuPoseExport = [ordered]@{
                        file = $posesFile; frames = $ModelFrames; joints = $poseJoints
                        bytes = (Get-Item -LiteralPath $posesFile).Length
                        ms = [Math]::Round($clock.Elapsed.TotalMilliseconds, 2)
                    }
                }
            }

            # Frame loop (software renderer).
            $frame = [DqixModelFrame]::new($Width, $Height, $options.BackgroundR, $options.BackgroundG, $options.BackgroundB)
            $bitmap = [Drawing.Bitmap]::new($Width, $Height, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $evalList = [System.Collections.Generic.List[double]]::new()
            $rasterList = [System.Collections.Generic.List[double]]::new()
            $bitmapList = [System.Collections.Generic.List[double]]::new()
            $totalList = [System.Collections.Generic.List[double]]::new()
            $allocList = [System.Collections.Generic.List[long]]::new()
            $samples = [System.Collections.Generic.List[string]]::new()
            $submittedTotal = 0
            $turnedFallbackUsed = $false
            $visibleGeometry = $false
            try {
                for ($i = 0; $i -lt $ModelFrames; $i++) {
                    $allocBefore = [AppDomain]::CurrentDomain.MonitoringTotalAllocatedMemorySize
                    $clock.Restart()
                    if ($mesh.Clips.Count -gt 0) {
                        $duration = [Math]::Max(0.02, $mesh.Clips[0].Duration)
                        $seconds = ($i / 60.0) % $duration
                        [DqixModelSkin]::Pose($mesh, 0, $seconds, $true)
                    }
                    if ($mesh.MaterialTracks.Count -gt 0 -or $mesh.PatternClips.Count -gt 0) { [DqixModelSkin]::ApplyMaterialAnimation($mesh, $i) }
                    $evalMs = $clock.Elapsed.TotalMilliseconds
                    $clock.Restart()
                    $submitted = [DqixModelRasterizer]::Render($frame, $camera, $mesh.Parts, $resolver, $options, $token)
                    $rasterMs = $clock.Elapsed.TotalMilliseconds
                    $clock.Restart()
                    $frame.CopyTo($bitmap)
                    $bitmapMs = $clock.Elapsed.TotalMilliseconds
                    $allocAfter = [AppDomain]::CurrentDomain.MonitoringTotalAllocatedMemorySize
                    $allocDelta = [long]($allocAfter - $allocBefore)
                    $submittedTotal = $submitted
                    $turnedFallbackUsed = [bool]$frame.UsedTurnedYawFallback
                    $visibleGeometry = [bool]$frame.HasVisibleGeometry
                    $total = $evalMs + $rasterMs + $bitmapMs
                    $evalList.Add($evalMs); $rasterList.Add($rasterMs); $bitmapList.Add($bitmapMs); $totalList.Add($total); $allocList.Add($allocDelta)
                    $samples.Add(("{0},{1:0.###},{2:0.###},{3:0.###},{4:0.###},{5}" -f $i, $evalMs, $rasterMs, $bitmapMs, $total, $allocDelta))
                }
                $softwarePng = Join-Path $E ("software\{0}.png" -f $category)
                $bitmap.Save($softwarePng, [Drawing.Imaging.ImageFormat]::Png)
            } finally { $bitmap.Dispose() }

            $totalIn = [double[]]$totalList.ToArray()
            $rasterIn = [double[]]$rasterList.ToArray()
            $evalIn = [double[]]$evalList.ToArray()
            $bitmapIn = [double[]]$bitmapList.ToArray()
            $meanTotal = 0.0; foreach ($v in $totalIn) { $meanTotal += $v }; if ($totalIn.Count -gt 0) { $meanTotal = $meanTotal / $totalIn.Count }
            $allocSum = [long]0; foreach ($v in $allocList) { $allocSum += $v }
            $entry.submittedPartsLastFrame = $submittedTotal
            $entry.visibleGeometry = $visibleGeometry
            $entry.turnedYawFallbackUsed = $turnedFallbackUsed
            $entry.softwarePng = $softwarePng
            $entry.frameLoop = [ordered]@{
                frames = $ModelFrames
                animationEvalMs = Get-Stats $evalIn
                rasterizationMs = Get-Stats $rasterIn
                bitmapConversionMs = Get-Stats $bitmapIn
                frameTotalMs = Get-Stats $totalIn
                frameMeanMs = [Math]::Round($meanTotal, 3)
                averageFpsHeadless = if ($meanTotal -gt 0) { [Math]::Round(1000.0 / $meanTotal, 2) } else { 0.0 }
                allocatedBytesPerFrame = if ($allocList.Count -gt 0) { [long]($allocSum / $allocList.Count) } else { 0 }
                peakWorkingSetMb = [Math]::Round($peakProcess.PeakWorkingSet64 / 1MB, 1)
                framePresentationMs = $null
                framePresentationNote = 'Not measured: headless render loop, no window present or VSync. bitmapConversionMs is the software frame copy proxy.'
            }
            [IO.File]::WriteAllLines((Join-Path $E ("samples\{0}-frames.csv" -f $category)), @('frame,animation_eval_ms,raster_ms,bitmap_ms,total_ms,allocated_bytes') + $samples.ToArray())

            # GPU offscreen probe (OpenGL backend, same exported verified scene).
            if ($gpuAvailable) {
                # Slice 3: export the verified scene AFTER the software frame loop so the static GPU
                # scene carries the final frame's evaluated material/UV/pattern state (maps still
                # compare frame 0 to frame 0).
                $exportStats = [DqixExportStats]::new()
                $clock.Restart()
                $null = [DqixRenderSceneAdapter]::ExportScene($mesh, [string]$ctx.Id, [IO.Path]::GetFileName(($ctx.Source -split ' > ')[-1]), [string]$ctx.Source, [string]$ctx.SourceSHA256, $commit, $resolver, $scenePath, $exportStats)
                $entry.gpuSceneExportMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 2)
                $entry.gpuSceneExport = [ordered]@{
                    file = $scenePath; bytes = (Get-Item -LiteralPath $scenePath).Length
                    parts = $exportStats.ExportedParts; vertices = $exportStats.Vertices; triangles = $exportStats.Triangles
                    materials = $exportStats.Materials; textures = $exportStats.Textures
                    texturedParts = $exportStats.Textured; flatParts = $exportStats.Flat; missingTextureParts = $exportStats.Missing
                    hiddenParts = $exportStats.Hidden; skippedDegenerateParts = $exportStats.SkippedDegenerate
                    skinned = $exportStats.Skinned; joints = $exportStats.Joints; skinnedParts = $exportStats.SkinnedParts; skinnedVertices = $exportStats.SkinnedVertices
                    stateFrame = $ModelFrames - 1
                }
                $gpuPng = Join-Path $E ("gpu\{0}.png" -f $category)
                $gpuReport = Join-Path $E ("gpu\{0}.json" -f $category)
                $gpuLog = Join-Path $E ("logs\gpu-{0}.log" -f $category)
                $probeArgs = @($GpuProbeDll, '--scene', $scenePath, '--out', $gpuPng, '--report', $gpuReport, '--width', [string]$Width, '--height', [string]$Height, '--frames', [string]$ModelFrames, '--backend', 'opengl')
                $probeArgs += (Get-CameraArgs $camera)
                if ($options.FallbackTwoSidedWhenBlank) { $probeArgs += '--fallback-two-sided' }
                if ($options.FallbackIgnoreAlphaWhenBlank) { $probeArgs += '--fallback-ignore-alpha' }
                if ($options.FallbackTurnedYawWhenBlank) { $probeArgs += @('--fallback-turned-yaw', '--turned-yaw', (Format-Number $options.TurnedYaw)) }
                if ($posesFile) { $probeArgs += @('--poses', $posesFile) }
                $probeOutput = & $DotnetPath @probeArgs 2>&1
                $probeExit = $LASTEXITCODE
                [IO.File]::WriteAllLines($gpuLog, @($probeOutput | ForEach-Object { [string]$_ }))
                if ($category -eq 'simple-static-model') {
                    # Software fallback selection check: the probe must refuse to draw with the GPU and
                    # report that software is the existing DqixModelRasterizer path (exit code 3).
                    # Native stderr under ErrorActionPreference=Stop raises in Windows PowerShell 5.1,
                    # so relax it for this call and judge the message text too.
                    $savedPreference = $ErrorActionPreference
                    $ErrorActionPreference = 'Continue'
                    try {
                        $selectorOutput = & $DotnetPath @($GpuProbeDll, '--scene', $scenePath, '--out', (Join-Path $E 'logs\selector-software.png'), '--backend', 'software') 2>&1
                        $selectorExit = $LASTEXITCODE
                    } finally { $ErrorActionPreference = $savedPreference }
                    $selectorText = (($selectorOutput | ForEach-Object { [string]$_ }) -join ' ')
                    [IO.File]::WriteAllLines((Join-Path $E 'logs\selector-software.log'), @($selectorOutput | ForEach-Object { [string]$_ }))
                    $entry['softwareFallbackSelection'] = [ordered]@{ requested = 'software'; exitCode = $selectorExit; accepted = [bool](($selectorExit -eq 3) -or $selectorText.Contains('Software backend is the existing DqixModelRasterizer path')); message = $selectorText }
                }
                if ($probeExit -ne 0 -or !(Test-Path -LiteralPath $gpuReport -PathType Leaf)) {
                    $entry.gpu = [ordered]@{ status = 'failed'; exitCode = $probeExit; log = $gpuLog; message = (($probeOutput | ForEach-Object { [string]$_ }) -join ' | ') }
                    $failures.Add("GPU probe failed for $category (exit $probeExit)")
                } else {
                    $gpuJson = Get-Content -LiteralPath $gpuReport -Raw | ConvertFrom-Json
                    $pixelCompare = Compare-PngPair -SoftwarePng $softwarePng -GpuPng $gpuPng -W $Width -H $Height
                    $entry.gpu = [ordered]@{
                        status = 'rendered'
                        png = $gpuPng
                        reportFile = $gpuReport
                        backend = [string]$gpuJson.backend
                        device = [string]$gpuJson.device
                        width = [int]$gpuJson.width
                        height = [int]$gpuJson.height
                        partsUploaded = [int]$gpuJson.partsUploaded
                        materialsUploaded = [int]$gpuJson.materialsUploaded
                        texturesUploaded = [int]$gpuJson.texturesUploaded
                        verticesUploaded = [int]$gpuJson.verticesUploaded
                        trianglesUploaded = [int]$gpuJson.trianglesUploaded
                        vertexBufferBytes = [long]$gpuJson.vertexBufferBytes
                        indexBufferBytes = [long]$gpuJson.indexBufferBytes
                        textureBytes = [long]$gpuJson.textureBytes
                        skeletonJoints = [int]$gpuJson.skeletonJoints
                        boneCount = [int]$gpuJson.boneCount
                        skinnedParts = [int]$gpuJson.skinnedParts
                        skinnedVertices = [int]$gpuJson.skinnedVertices
                        poseFrames = [int]$gpuJson.poseFrames
                        lastPoseFrame = [int]$gpuJson.lastPoseFrame
                        uploadMs = [double]$gpuJson.uploadMs
                        framesRendered = [int]$gpuJson.framesRendered
                        frameMeanMs = [double]$gpuJson.frameMeanMs
                        frameP50Ms = [double]$gpuJson.frameP50Ms
                        frameP95Ms = [double]$gpuJson.frameP95Ms
                        frameP99Ms = [double]$gpuJson.frameP99Ms
                        frameMaxMs = [double]$gpuJson.frameMaxMs
                        averageFps = [double]$gpuJson.averageFps
                        allocatedBytesPerFrame = [long]$gpuJson.allocatedBytesPerFrame
                        drawCallsPerFrame = [int]$gpuJson.drawCallsPerFrame
                        partsDrawn = [int]$gpuJson.partsDrawn
                        partsCulled = if ($gpuJson.PSObject.Properties['partsCulled']) { [int]$gpuJson.partsCulled } else { 0 }
                        partsHidden = [int]$gpuJson.partsHidden
                        trianglesPerFrame = [int]$gpuJson.trianglesPerFrame
                        hasVisibleGeometry = if ($gpuJson.PSObject.Properties['hasVisibleGeometry']) { [bool]$gpuJson.hasVisibleGeometry } else { $true }
                        usedIgnoreAlphaFallback = if ($gpuJson.PSObject.Properties['usedIgnoreAlphaFallback']) { [bool]$gpuJson.usedIgnoreAlphaFallback } else { $false }
                        usedNativeOpacityDisabledFallback = if ($gpuJson.PSObject.Properties['usedNativeOpacityDisabledFallback']) { [bool]$gpuJson.usedNativeOpacityDisabledFallback } else { $false }
                        usedTwoSidedFallback = if ($gpuJson.PSObject.Properties['usedTwoSidedFallback']) { [bool]$gpuJson.usedTwoSidedFallback } else { $false }
                        usedTurnedYawFallback = if ($gpuJson.PSObject.Properties['usedTurnedYawFallback']) { [bool]$gpuJson.usedTurnedYawFallback } else { $false }
                        renderAttempts = if ($gpuJson.PSObject.Properties['renderAttempts']) { [int]$gpuJson.renderAttempts } else { 1 }
                        peakWorkingSetMb = [double]$gpuJson.peakWorkingSetMb
                        pngSha256 = [string]$gpuJson.pngSha256
                        pixelCompare = $pixelCompare
                    }
                }
            }
            $entry.status = 'measured'
            Write-Host ("  parts={0} tris={1} tex={2} clips={3} bta={4} load={5:0}ms cached={6:0}ms rasterP50={7:0.00}ms totalP50={8:0.00}ms fpsHeadless={9:0.0} texDecode={10:0.0}ms{11}" -f $entry.parts, $entry.triangles, $entry.textureCount, $entry.skeletalClips, $entry.materialTracks, $entry.modelDecodeLoadMsCold, $entry.cachedLoadMs, $entry.frameLoop.rasterizationMs.p50Ms, $entry.frameLoop.frameTotalMs.p50Ms, $entry.frameLoop.averageFpsHeadless, $entry.textureDecodeMs, $(if ($entry.gpu -and $entry.gpu.status -eq 'rendered') { " gpuFps={0:0.0} gpuP50={1:0.00}ms exact={2}" -f $entry.gpu.averageFps, $entry.gpu.frameP50Ms, $entry.gpu.pixelCompare.exactMatchFraction } else { '' }))
        } catch {
            $entry.status = 'failed'
            $entry.error = $_.Exception.Message
            $failures.Add(("Model {0}: {1}" -f $category, $_.Exception.Message))
            Write-Host ("  FAILED: {0}" -f $_.Exception.Message)
        }
        $modelResults.Add($entry)
    }
    }

    # --- Maps ---------------------------------------------------------------------------------
    if (!$SkipMaps -and [String]::IsNullOrWhiteSpace($Category)) {
        $options = $library.ModelOptions
        $options.CacheDirectory = $modelCache
        foreach ($pick in $MapPicks) {
            $category = $pick.Category
            $area = $pick.Area
            $entry = [ordered]@{ category = $category; area = $area; pickBasis = $pick.PickBasis; status = 'pending'; gpu = $null; gpuNote = '' }
            Write-Host ("MAP {0} ({1}) ..." -f $category, $area)
            $scene = $null
            try {
                $clock.Restart()
                $scene = [DqixAreaScenes]::Load($options, $area, $token, $null)
                $entry.sceneLoadMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 2)
                $entry.states = $scene.States.Count
                $entry.instances = $scene.Instances
                $entry.resources = $scene.Resources
                $entry.missingResources = $scene.MissingResources
                $entry.patternTracks = $scene.PatternTracks
                $entry.uvTracks = $scene.UVTracks
                $entry.colorTracks = $scene.ColorTracks
                $entry.skeletalInstances = $scene.SkeletalInstances
                $entry.untexturedParts = $scene.UntexturedParts
                $entry.sourceFrames = $scene.SourceFrames

                $clock.Restart()
                $parts = $scene.Evaluate(0, 0)
                $entry.geometryEvalFirstMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 2)
                $triangles = 0; $texturedParts = 0
                foreach ($p in $parts) { $triangles += [int]($p.Indices.Count / 3); if ($p.TexturePath) { $texturedParts++ } }
                $entry.parts = $parts.Count
                $entry.triangles = $triangles
                $entry.texturedParts = $texturedParts

                $clock.Restart()
                $mapCamera = [DqixAreaCamera]::new()
                $mapCamera.Fit($scene.Bounds, $aspect)
                $camera = $mapCamera.Snapshot()
                $rasterOptions = [DqixAreaScenes]::SceneRasterOptions($false)
                $resolver = [Func[DqixModelPart, DqixModelTexture]]{ param($p) return $scene.Texture($p) }
                $entry.sceneAssemblyMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 3)
                $frame0Png = Join-Path $E ("software\map-{0}-frame0.png" -f $category)
                $mapScenePath = $null
                if ($gpuAvailable) {
                    # Frame-0 evaluated map geometry -> neutral scene. Map animation stays on the software path.
                    $mapScenePath = Join-Path $E ("scenes\map-{0}.dqixscene" -f $category)
                    $mapExportStats = [DqixExportStats]::new()
                    $clock.Restart()
                    $null = [DqixRenderSceneAdapter]::ExportMapScene($parts, ('map-' + $area), $area, ('map ' + $area), '', $commit, $resolver,
                        [float]$camera.Center.X, [float]$camera.Center.Y, [float]$camera.Center.Z, [float]$camera.Radius, $mapScenePath, $mapExportStats)
                    $entry.gpuSceneExportMs = [Math]::Round($clock.Elapsed.TotalMilliseconds, 2)
                    $entry.gpuSceneExport = [ordered]@{
                        file = $mapScenePath; bytes = (Get-Item -LiteralPath $mapScenePath).Length
                        parts = $mapExportStats.ExportedParts; vertices = $mapExportStats.Vertices; triangles = $mapExportStats.Triangles
                        materials = $mapExportStats.Materials; textures = $mapExportStats.Textures
                        texturedParts = $mapExportStats.Textured; flatParts = $mapExportStats.Flat; missingTextureParts = $mapExportStats.Missing
                        hiddenParts = $mapExportStats.Hidden; skippedDegenerateParts = $mapExportStats.SkippedDegenerate
                    }
                }

                $frame = [DqixModelFrame]::new($Width, $Height, $rasterOptions.BackgroundR, $rasterOptions.BackgroundG, $rasterOptions.BackgroundB)
                $bitmap = [Drawing.Bitmap]::new($Width, $Height, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
                $evalList = [System.Collections.Generic.List[double]]::new()
                $rasterList = [System.Collections.Generic.List[double]]::new()
                $bitmapList = [System.Collections.Generic.List[double]]::new()
                $totalList = [System.Collections.Generic.List[double]]::new()
                $allocList = [System.Collections.Generic.List[long]]::new()
                $samples = [System.Collections.Generic.List[string]]::new()
                $visibleGeometry = $false
                try {
                    for ($i = 0; $i -lt $MapFrames; $i++) {
                        $allocBefore = [AppDomain]::CurrentDomain.MonitoringTotalAllocatedMemorySize
                        $clock.Restart()
                        $frameParts = $scene.EvaluateAt(0, $i)
                        $evalMs = $clock.Elapsed.TotalMilliseconds
                        $clock.Restart()
                        $submitted = [DqixModelRasterizer]::Render($frame, $camera, $frameParts, $resolver, $rasterOptions, $token)
                        $rasterMs = $clock.Elapsed.TotalMilliseconds
                        $clock.Restart()
                        $frame.CopyTo($bitmap)
                        if ($i -eq 0) { $bitmap.Save($frame0Png, [Drawing.Imaging.ImageFormat]::Png) }
                        $bitmapMs = $clock.Elapsed.TotalMilliseconds
                        $allocAfter = [AppDomain]::CurrentDomain.MonitoringTotalAllocatedMemorySize
                        $allocDelta = [long]($allocAfter - $allocBefore)
                        $visibleGeometry = [bool]$frame.HasVisibleGeometry
                        $total = $evalMs + $rasterMs + $bitmapMs
                        $evalList.Add($evalMs); $rasterList.Add($rasterMs); $bitmapList.Add($bitmapMs); $totalList.Add($total); $allocList.Add($allocDelta)
                        $samples.Add(("{0},{1:0.###},{2:0.###},{3:0.###},{4:0.###},{5}" -f $i, $evalMs, $rasterMs, $bitmapMs, $total, $allocDelta))
                    }
                    $softwarePng = Join-Path $E ("software\{0}.png" -f $category)
                    $bitmap.Save($softwarePng, [Drawing.Imaging.ImageFormat]::Png)
                } finally { $bitmap.Dispose() }

                $totalIn = [double[]]$totalList.ToArray()
                $meanTotal = 0.0; foreach ($v in $totalIn) { $meanTotal += $v }; if ($totalIn.Count -gt 0) { $meanTotal = $meanTotal / $totalIn.Count }
                $allocSum = [long]0; foreach ($v in $allocList) { $allocSum += $v }
                $entry.visibleGeometry = $visibleGeometry
                $entry.softwarePng = $softwarePng
                $entry.frameLoop = [ordered]@{
                    frames = $MapFrames
                    geometryEvaluationMs = Get-Stats ([double[]]$evalList.ToArray())
                    rasterizationMs = Get-Stats ([double[]]$rasterList.ToArray())
                    bitmapConversionMs = Get-Stats ([double[]]$bitmapList.ToArray())
                    frameTotalMs = Get-Stats $totalIn
                    frameMeanMs = [Math]::Round($meanTotal, 3)
                    averageFpsHeadless = if ($meanTotal -gt 0) { [Math]::Round(1000.0 / $meanTotal, 2) } else { 0.0 }
                    allocatedBytesPerFrame = if ($allocList.Count -gt 0) { [long]($allocSum / $allocList.Count) } else { 0 }
                    peakWorkingSetMb = [Math]::Round($peakProcess.PeakWorkingSet64 / 1MB, 1)
                    framePresentationMs = $null
                    framePresentationNote = 'Not measured: headless render loop, no window present or VSync.'
                }
                [IO.File]::WriteAllLines((Join-Path $E ("samples\{0}-frames.csv" -f $category)), @('frame,geometry_eval_ms,raster_ms,bitmap_ms,total_ms,allocated_bytes') + $samples.ToArray())
                if ($gpuAvailable -and $mapScenePath) {
                    $mapGpuPng = Join-Path $E ("gpu\map-{0}.png" -f $category)
                    $mapGpuReport = Join-Path $E ("gpu\map-{0}.json" -f $category)
                    $mapGpuLog = Join-Path $E ("logs\gpu-map-{0}.log" -f $category)
                    $mapProbeArgs = @($GpuProbeDll, '--scene', $mapScenePath, '--out', $mapGpuPng, '--report', $mapGpuReport, '--width', [string]$Width, '--height', [string]$Height, '--frames', [string]$MapFrames, '--backend', 'opengl')
                    $mapProbeArgs += (Get-CameraArgs $camera)
                    $mapProbeOutput = & $DotnetPath @mapProbeArgs 2>&1
                    $mapProbeExit = $LASTEXITCODE
                    [IO.File]::WriteAllLines($mapGpuLog, @($mapProbeOutput | ForEach-Object { [string]$_ }))
                    $entry.gpuNote = 'GPU map scene is the frame-0 evaluated geometry uploaded once; map animation stays on the software path.'
                    if ($mapProbeExit -ne 0 -or !(Test-Path -LiteralPath $mapGpuReport -PathType Leaf)) {
                        $entry.gpu = [ordered]@{ status = 'failed'; exitCode = $mapProbeExit; log = $mapGpuLog; message = (($mapProbeOutput | ForEach-Object { [string]$_ }) -join ' | ') }
                        $failures.Add("GPU probe failed for map $category (exit $mapProbeExit)")
                    } else {
                        $mapGpuJson = Get-Content -LiteralPath $mapGpuReport -Raw | ConvertFrom-Json
                        $mapPixelCompare = $null
                        if (Test-Path -LiteralPath $frame0Png -PathType Leaf) { $mapPixelCompare = Compare-PngPair -SoftwarePng $frame0Png -GpuPng $mapGpuPng -W $Width -H $Height }
                        $entry.softwareFrame0Png = $frame0Png
                        $entry.gpu = [ordered]@{
                            status = 'rendered'
                            png = $mapGpuPng
                            reportFile = $mapGpuReport
                            backend = [string]$mapGpuJson.backend
                            device = [string]$mapGpuJson.device
                            width = [int]$mapGpuJson.width
                            height = [int]$mapGpuJson.height
                            partsUploaded = [int]$mapGpuJson.partsUploaded
                            materialsUploaded = [int]$mapGpuJson.materialsUploaded
                            texturesUploaded = [int]$mapGpuJson.texturesUploaded
                            verticesUploaded = [int]$mapGpuJson.verticesUploaded
                            trianglesUploaded = [int]$mapGpuJson.trianglesUploaded
                            vertexBufferBytes = [long]$mapGpuJson.vertexBufferBytes
                            indexBufferBytes = [long]$mapGpuJson.indexBufferBytes
                            textureBytes = [long]$mapGpuJson.textureBytes
                            uploadMs = [double]$mapGpuJson.uploadMs
                            framesRendered = [int]$mapGpuJson.framesRendered
                            frameMeanMs = [double]$mapGpuJson.frameMeanMs
                            frameP50Ms = [double]$mapGpuJson.frameP50Ms
                            frameP95Ms = [double]$mapGpuJson.frameP95Ms
                            frameP99Ms = [double]$mapGpuJson.frameP99Ms
                            frameMaxMs = [double]$mapGpuJson.frameMaxMs
                            averageFps = [double]$mapGpuJson.averageFps
                            allocatedBytesPerFrame = [long]$mapGpuJson.allocatedBytesPerFrame
                            drawCallsPerFrame = [int]$mapGpuJson.drawCallsPerFrame
                            partsDrawn = [int]$mapGpuJson.partsDrawn
                            partsCulled = [int]$mapGpuJson.partsCulled
                            partsHidden = [int]$mapGpuJson.partsHidden
                            trianglesPerFrame = [int]$mapGpuJson.trianglesPerFrame
                            peakWorkingSetMb = [double]$mapGpuJson.peakWorkingSetMb
                            pngSha256 = [string]$mapGpuJson.pngSha256
                            pixelCompare = $mapPixelCompare
                        }
                    }
                }
                $entry.status = 'measured'
                Write-Host ("  states={0} instances={1} tris={2} load={3:0}ms evalP50={4:0.00}ms rasterP50={5:0.00}ms totalP50={6:0.00}ms fpsHeadless={7:0.0}" -f $entry.states, $entry.instances, $entry.triangles, $entry.sceneLoadMs, $entry.frameLoop.geometryEvaluationMs.p50Ms, $entry.frameLoop.rasterizationMs.p50Ms, $entry.frameLoop.frameTotalMs.p50Ms, $entry.frameLoop.averageFpsHeadless)
            } catch {
                $entry.status = 'failed'
                $entry.error = $_.Exception.Message
                $failures.Add(("Map {0} ({1}): {2}" -f $category, $area, $_.Exception.Message))
                Write-Host ("  FAILED: {0}" -f $_.Exception.Message)
            } finally {
                if ($scene) { try { $scene.Dispose() } catch { } }
            }
            $mapResults.Add($entry)
        }
    }

    $startupInfo.peakWorkingSetMb = [Math]::Round($peakProcess.PeakWorkingSet64 / 1MB, 1)
} finally {
    try {
        if ([IO.Directory]::Exists($scratch) -and (Split-Path -Leaf $scratch) -like 'agent2-gpu-bench-*') { [IO.Directory]::Delete($scratch, $true) }
    } catch { Write-Host ('scratch cleanup failed: ' + $_.Exception.Message) }
}

# --- Write machine-readable results ------------------------------------------------------------
$finishedUtc = [DateTime]::UtcNow
$baseline = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-rendering-baseline'
    runStartedUtc = $startedUtc.ToString('o')
    runFinishedUtc = $finishedUtc.ToString('o')
    host = $hostStage
    startup = $startupInfo
    benchmark = [ordered]@{
        frameCountModels = $ModelFrames
        frameCountMaps = if ($SkipMaps) { 0 } else { $MapFrames }
        resolution = [ordered]@{ width = $Width; height = $Height }
        fpsDefinition = 'Headless render-loop rate = 1000 / mean(animation or geometry evaluation + software rasterization + bitmap copy). No window presentation, vsync or compositor.'
        allocationDefinition = 'AppDomain MonitoringTotalAllocatedMemorySize delta around one frame iteration, including this script''s loop overhead.'
        gpuDefinition = 'OpenGL 3.3 offscreen backend through tools/DqixRenderBench, hidden WGL window + FBO; frame time is RenderFrame including GL finish and glReadPixels. Animated skinned models cycle exported per-frame skin matrices (GPU skeletal skinning); maps upload the frame-0 evaluated scene once. Readback reuses one buffer, so allocatedBytesPerFrame should stay near zero.'
        measurements = 'Averages and percentiles are over the configured frame count of a single run on this PC.'
        skippedModels = [bool]$SkipModels
    }
    modelPicks = @($ModelPicks | ForEach-Object { [ordered]@{ category = $_.Category; match = $_.Match; basis = $_.PickBasis } })
    mapPicks = @($MapPicks | ForEach-Object { [ordered]@{ category = $_.Category; area = $_.Area; basis = $_.PickBasis } })
    models = $modelResults.ToArray()
    maps = if ($SkipMaps) { @() } else { $mapResults.ToArray() }
    failures = $failures.ToArray()
}
$jsonPath = Join-Path $E 'baseline.json'
$baseline | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $jsonPath -Encoding UTF8

# --- Markdown summary --------------------------------------------------------------------------
$md = [System.Collections.Generic.List[string]]::new()
$md.Add('# DQIX rendering baseline - generated summary')
$md.Add('')
$md.Add(('Run: {0} to {1}' -f $startedUtc.ToString('o'), $finishedUtc.ToString('o')))
$md.Add(('Host: {0} | CPU {1} | RAM {2} GB | GPU {3}' -f $hostStage.hostName, $hostStage.cpu, $hostStage.ramGb, ($hostStage.gpuAdapters -join '; ')))
$md.Add(('Repository commit: {0} (worktree dirty: {1}) | baseline b244752e51c4ced8ca4ec985c31119f732d3844b' -f $commit, $worktreeDirty))
$md.Add(('Startup: {0} s, {1} items; model index: {2} s, {3} contexts' -f $startupInfo.startupSeconds, $startupInfo.libraryItems, $startupInfo.indexSeconds, $startupInfo.indexContexts))
$md.Add(('Resolution {0}x{1}; {2} model frames, {3} map frames. FPS is headless render-loop only (no presentation/VSync).' -f $Width, $Height, $(if ($SkipModels) { 0 } else { $ModelFrames }), $(if ($SkipMaps) { 0 } else { $MapFrames })))
$md.Add('')
$md.Add('## Model benchmark picks and results')
$md.Add('')
$md.Add('| Category | Resource id / source | Parts | Tris | Tex | Clips (skeletal/material/pattern) | Cold load ms | Cached load ms | Texture decode ms | Scene assembly ms | Anim eval p50 ms | Raster p50/p95/p99 ms | Bitmap p50 ms | Frame total p50/p95/p99 ms | Headless FPS | Alloc/frame bytes | Peak WS MB |')
$md.Add('| --- | --- | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: | --- | ---: | --- | ---: | ---: | ---: |')
foreach ($m in $modelResults) {
    if ($m.status -eq 'measured') {
        $fl = $m.frameLoop
        $md.Add(('| {0} | {1} | {2} | {3} | {4} | {5}/{6}/{7} | {8} | {9} | {10} | {11} | {12} | {13}/{14}/{15} | {16} | {17}/{18}/{19} | {20} | {21} | {22} |' -f $m.category, $m.source, $m.parts, $m.triangles, $m.textureCount, $m.skeletalClips, $m.materialTracks, $m.patternClips, $m.modelDecodeLoadMsCold, $m.cachedLoadMs, $m.textureDecodeMs, $m.sceneAssemblyMs, $fl.animationEvalMs.p50Ms, $fl.rasterizationMs.p50Ms, $fl.rasterizationMs.p95Ms, $fl.rasterizationMs.p99Ms, $fl.bitmapConversionMs.p50Ms, $fl.frameTotalMs.p50Ms, $fl.frameTotalMs.p95Ms, $fl.frameTotalMs.p99Ms, $fl.averageFpsHeadless, $fl.allocatedBytesPerFrame, $fl.peakWorkingSetMb))
    } elseif ($m.status -eq 'expected-refusal') {
        $md.Add(('| {0} | {1} | refused: {2} |' -f $m.category, $m.source, $m.refusalMessage))
    } else {
        $md.Add(('| {0} | {1} | FAILED: {2} |' -f $m.category, $m.source, $m.error))
    }
}
$md.Add('')
$md.Add('## Map benchmark picks and results')
$md.Add('')
if ($SkipMaps) { $md.Add('Maps skipped (-SkipMaps).') } else {
    $md.Add('| Category | Area | States | Instances | Parts | Tris | Tracks pattern/UV/colour | Scene load ms | Geometry eval p50 ms | Raster p50/p95/p99 ms | Bitmap p50 ms | Frame total p50/p95/p99 ms | Headless FPS | Alloc/frame bytes | Peak WS MB |')
    $md.Add('| --- | --- | ---: | ---: | ---: | ---: | --- | ---: | ---: | --- | ---: | --- | ---: | ---: | ---: |')
    foreach ($m in $mapResults) {
        if ($m.status -eq 'measured') {
            $fl = $m.frameLoop
            $md.Add(('| {0} | {1} | {2} | {3} | {4} | {5} | {6}/{7}/{8} | {9} | {10} | {11}/{12}/{13} | {14} | {15}/{16}/{17} | {18} | {19} | {20} |' -f $m.category, $m.area, $m.states, $m.instances, $m.parts, $m.triangles, $m.patternTracks, $m.uvTracks, $m.colorTracks, $m.sceneLoadMs, $fl.geometryEvaluationMs.p50Ms, $fl.rasterizationMs.p50Ms, $fl.rasterizationMs.p95Ms, $fl.rasterizationMs.p99Ms, $fl.bitmapConversionMs.p50Ms, $fl.frameTotalMs.p50Ms, $fl.frameTotalMs.p95Ms, $fl.frameTotalMs.p99Ms, $fl.averageFpsHeadless, $fl.allocatedBytesPerFrame, $fl.peakWorkingSetMb))
        } else {
            $md.Add(('| {0} | {1} | FAILED: {2} |' -f $m.category, $m.area, $m.error))
        }
    }
}
$md.Add('')
$md.Add('## GPU offscreen comparison (OpenGL 3.3)')
$md.Add('')
$gpuLines = @($modelResults | Where-Object { $_.status -eq 'measured' -and $_.Contains('gpu') -and $null -ne $_.gpu -and $_.gpu.status -eq 'rendered' })
if ($gpuLines.Count -eq 0) { $md.Add('No GPU renders (skipped or unavailable).') } else {
    $md.Add(('Backend: {0}' -f $gpuLines[0].gpu.backend))
    $md.Add(('Device: {0}' -f $gpuLines[0].gpu.device))
    $md.Add('')
    $md.Add('| Category | Parts uploaded / drawn / culled / hidden | Tris drawn | Upload ms | GPU frame mean/p50/p95/p99 ms | GPU FPS | GPU alloc/frame bytes | Software PNG vs GPU PNG: differing px, exact fraction, mean abs channel diff |')
    $md.Add('| --- | --- | ---: | ---: | --- | ---: | ---: | --- |')
    foreach ($m in $gpuLines) {
        $g = $m.gpu
        $md.Add(('| {0} | {1}/{2}/{3}/{4} | {5} | {6} | {7}/{8}/{9}/{10} | {11} | {12} | {13}/{14}/{15} |' -f $m.category, $g.partsUploaded, $g.partsDrawn, $g.partsCulled, $g.partsHidden, $g.trianglesPerFrame, $g.uploadMs, $g.frameMeanMs, $g.frameP50Ms, $g.frameP95Ms, $g.frameP99Ms, $g.averageFps, $g.allocatedBytesPerFrame, $g.pixelCompare.differingPixels, $g.pixelCompare.exactMatchFraction, $g.pixelCompare.meanAbsChannelDiff))
    }
    $gpuMapLines = @($mapResults | Where-Object { $_.status -eq 'measured' -and $_.Contains('gpu') -and $null -ne $_.gpu -and $_.gpu.status -eq 'rendered' })
    if ($gpuMapLines.Count -gt 0) {
        $md.Add('')
        $md.Add('### Map scenes on the GPU path (frame-0 geometry)')
        $md.Add('')
        $md.Add('| Category | Parts uploaded / drawn / culled / hidden | Tris drawn | Upload ms | GPU frame mean/p50/p95/p99 ms | GPU FPS | GPU alloc/frame bytes | Software frame0 vs GPU PNG: differing px, exact fraction, mean abs channel diff |')
        $md.Add('| --- | --- | ---: | ---: | --- | ---: | ---: | --- |')
        foreach ($m in $gpuMapLines) {
            $g = $m.gpu
            $md.Add(('| {0} | {1}/{2}/{3}/{4} | {5} | {6} | {7}/{8}/{9}/{10} | {11} | {12} | {13}/{14}/{15} |' -f $m.category, $g.partsUploaded, $g.partsDrawn, $g.partsCulled, $g.partsHidden, $g.trianglesPerFrame, $g.uploadMs, $g.frameMeanMs, $g.frameP50Ms, $g.frameP95Ms, $g.frameP99Ms, $g.averageFps, $g.allocatedBytesPerFrame, $g.pixelCompare.differingPixels, $g.pixelCompare.exactMatchFraction, $g.pixelCompare.meanAbsChannelDiff))
        }
    }
}
$md.Add('')
$md.Add('## Failures')
$md.Add('')
if ($failures.Count -eq 0) { $md.Add('None.') } else { foreach ($f in $failures) { $md.Add('- ' + $f) } }
$mdPath = Join-Path $E 'baseline.md'
[IO.File]::WriteAllLines($mdPath, $md.ToArray(), [Text.UTF8Encoding]::new($false))

Write-Host ("WROTE {0} and {1}" -f $jsonPath, $mdPath)
if ($failures.Count -gt 0) {
    Write-Host ("FAILURES ({0}):" -f $failures.Count)
    foreach ($f in $failures) { Write-Host ("  - {0}" -f $f) }
    exit 1
}
Write-Host 'BASELINE OK'
exit 0
