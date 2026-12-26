<# .SYNOPSIS
Rom-free regression proof for the preview-completion proof scopes and visibility gate.
.DESCRIPTION
Checks that a background-only PNG and a degenerate triangle are not visible geometry passes, that a
flat-color model and a known textured model get only visible_geometry scope, and that the geometry
proof never claims material binding, animation playback or GUI opening. No ROM or workspace is used.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-preview-proof-policy-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('Dqix.Agent2.DqixPreviewCompletionProbe' -as [type])) {
    $DqixCompileExtras = @('tests/coverage/DqixPreviewCompletionProbe.cs')
    Push-Location $RepoRoot
    try { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}
$probe = [Dqix.Agent2.DqixPreviewCompletionProbe]
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (!$Value) { throw ('FAIL: ' + $Name) }
}

function New-Options([bool]$textured) {
    $o = [DqixModelRasterOptions]::new()
    $o.DrawTextured = $textured
    $o.TwoSided = $true
    $o.HonorDoubleSided = $true
    $o.Sampling = [DqixModelSampling]::Nearest
    $o.Supersample = 1
    $o.BackgroundR = 28; $o.BackgroundG = 32; $o.BackgroundB = 42
    return $o
}
function Render-Parts($parts, [bool]$textured, $lookup) {
    $camera = [DqixModelCamera]::new()
    $camera.Center = [Windows.Media.Media3D.Point3D]::new(1, 1, 0)
    $camera.Radius = 2.0; $camera.Distance = 6.0; $camera.Yaw = 0.6; $camera.Pitch = 0.2
    $frame = [DqixModelFrame]::new(96, 96, 28, 32, 42)
    [void][DqixModelRasterizer]::Render($frame, $camera, $parts, $lookup, (New-Options $textured), [Threading.CancellationToken]::None)
    return $frame
}
function Classify($frame) {
    $pass = $false; $kind = ''; $scope = ''; $reason = ''
    [Dqix.Agent2.DqixPreviewCompletionProbe]::ClassifyModelGeometry($frame, 1, [ref]$pass, [ref]$kind, [ref]$scope, [ref]$reason)
    return [pscustomobject]@{ Passed = $pass; Kind = $kind; Scope = $scope; Reason = $reason }
}

# 1. Background-only PNG / empty frame is not a geometry pass.
$background = [DqixModelFrame]::new(96, 96, 28, 32, 42)
$visible = -1
$isVisible = [Dqix.Agent2.DqixPreviewCompletionProbe]::IsVisibleGeometryFrame($background, [ref]$visible)
Assert 'Background-only frame has no visible geometry' (!$isVisible -and $visible -eq 0)
$bgProof = Classify $background
Assert 'Background-only frame gets named invisible result, not pass' (!$bgProof.Passed -and $bgProof.Scope -eq 'none' -and $bgProof.Kind -eq 'model-geometry-intentionally-invisible' -and $bgProof.Reason.Length -gt 0)
$bgPng = Join-Path $run 'background-only.png'
$bm = $background.ToBitmap()
try { $bm.Save($bgPng, [Drawing.Imaging.ImageFormat]::Png) } finally { $bm.Dispose() }
Assert 'Background-only PNG exists and still does not pass' ((Test-Path -LiteralPath $bgPng) -and !$bgProof.Passed)

# 2. Degenerate triangle (three collinear points) is not a geometry pass.
$degenerate = [DqixModelPart]::new()
$degenerate.ModelName = 'degenerate'; $degenerate.MaterialName = 'shape0'; $degenerate.MaterialIndex = 0
$degenerate.Disposition = 'native-geometry'; $degenerate.HasFlatColor = $true; $degenerate.NativeAlpha = 31; $degenerate.DoubleSided = $true
$degenerate.FlatR = 200; $degenerate.FlatG = 100; $degenerate.FlatB = 50
$degenerate.Positions.Add([Windows.Media.Media3D.Point3D]::new(0, 0, 0))
$degenerate.Positions.Add([Windows.Media.Media3D.Point3D]::new(1, 1, 0))
$degenerate.Positions.Add([Windows.Media.Media3D.Point3D]::new(2, 2, 0))
$degenerate.Indices.AddRange([int[]]@(0, 1, 2))
$degenerateParts = [Collections.Generic.List[DqixModelPart]]::new(); $degenerateParts.Add($degenerate)
$degenerateFrame = Render-Parts $degenerateParts $false $null
$degenerateProof = Classify $degenerateFrame
Assert 'Degenerate triangle sets no HasVisibleGeometry' (!$degenerateFrame.HasVisibleGeometry)
Assert 'Degenerate triangle gets named invisible refusal' (!$degenerateProof.Passed -and $degenerateProof.Scope -eq 'none' -and $degenerateProof.Kind -eq 'model-geometry-intentionally-invisible' -and $degenerateProof.Reason.Length -gt 0)

# 3. Flat-color model (committed synthetic unit.nsbmd) gets visible_geometry scope, not full_row.
$tempDir = Join-Path $run 'probe-model'; [void][IO.Directory]::CreateDirectory($tempDir)
$unitModel = Join-Path $RepoRoot 'tests\qa\synthetic\unit.nsbmd'
$kind = ''; $scope = ''; $reason = ''; $outputs = 0; $sha = ''
$flatPass = $probe::ProbeModelGeometry([IO.File]::ReadAllBytes($unitModel), 'unit.nsbmd', $tempDir, [ref]$kind, [ref]$scope, [ref]$reason, [ref]$outputs, [ref]$sha)
Assert 'Flat-color model passes as visible geometry' ($flatPass -and $outputs -gt 0 -and $sha.Length -eq 64 -and (Test-Path -LiteralPath (Join-Path $tempDir 'model.png')))
Assert 'Flat-color model proof scope is visible_geometry, not full_row' ($scope -eq 'visible_geometry' -and $kind -eq 'native-nsbmd-geometry-visible-flat-render' -and $reason.Length -eq 0)
Assert 'Flat-color model proof does not claim material binding, animation or GUI' ($kind -notmatch 'material|animation|gui|texture')

# 4. Known textured model still gets only geometry scope from this probe, never material binding.
$texPng = Join-Path $run 'known-texture.png'
$tb = New-Object System.Drawing.Bitmap(2, 2)
try {
    $tb.SetPixel(0, 0, [Drawing.Color]::Red); $tb.SetPixel(1, 0, [Drawing.Color]::Green)
    $tb.SetPixel(0, 1, [Drawing.Color]::Blue); $tb.SetPixel(1, 1, [Drawing.Color]::Yellow)
    $tb.Save($texPng, [Drawing.Imaging.ImageFormat]::Png)
} finally { $tb.Dispose() }
$texture = [DqixModelTexture]::FromFile($texPng)
$textured = [DqixModelPart]::new()
$textured.ModelName = 'known-textured'; $textured.MaterialName = 'shape0'; $textured.MaterialIndex = 0
$textured.Disposition = 'native-geometry'; $textured.HasFlatColor = $false; $textured.NativeAlpha = 31; $textured.DoubleSided = $true
$textured.TexturePath = $texPng; $textured.MaterialTextureName = 'known-texture'
$textured.Positions.Add([Windows.Media.Media3D.Point3D]::new(0, 0, 0))
$textured.Positions.Add([Windows.Media.Media3D.Point3D]::new(2, 0, 0))
$textured.Positions.Add([Windows.Media.Media3D.Point3D]::new(2, 2, 0))
$textured.Positions.Add([Windows.Media.Media3D.Point3D]::new(0, 2, 0))
$textured.UV.Add([Windows.Point]::new(0, 0)); $textured.UV.Add([Windows.Point]::new(1, 0))
$textured.UV.Add([Windows.Point]::new(1, 1)); $textured.UV.Add([Windows.Point]::new(0, 1))
$textured.Indices.AddRange([int[]]@(0, 1, 2, 0, 2, 3))
$texturedParts = [Collections.Generic.List[DqixModelPart]]::new(); $texturedParts.Add($textured)
$lookup = [Func[DqixModelPart, DqixModelTexture]]{ param($p) return $texture }
$texturedFrame = Render-Parts $texturedParts $true $lookup
$texturedProof = Classify $texturedFrame
$texturedVisible = -1
$texturedIsVisible = [Dqix.Agent2.DqixPreviewCompletionProbe]::IsVisibleGeometryFrame($texturedFrame, [ref]$texturedVisible)
Assert 'Known textured model renders visible pixels' ($texturedIsVisible -and $texturedVisible -gt 100)
Assert 'Known textured model proof is geometry-only, not verified material binding' ($texturedProof.Passed -and $texturedProof.Scope -eq 'visible_geometry' -and $texturedProof.Kind -eq 'native-nsbmd-geometry-visible-flat-render' -and $texturedProof.Kind -notmatch 'material|binding|palette')

Write-Output ('PASS: ' + $checks.Count + ' preview proof-policy checks.')
Write-Output 'NOT RUN: full 13,605-row probe rerun and Agent 2 manifest/ledger integration.'
try { Remove-Item -LiteralPath $run -Recurse -Force } catch { }
