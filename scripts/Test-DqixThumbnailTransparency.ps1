# Failing-first headless test for thumbnail transparency and missing thumbnails (Jay defect 2,
# 2026-12-27). No ROM or checkpoint is required.
# Cases:
#  - A high-resolution supersampled render whose only visible pixel averages back to the
#    background colour keeps one real pixel after Downsample, so a valid mesh never yields a blank
#    44x44 thumbnail (the eight sparse map/effect models).
#  - An all-NativeAlpha-0 effect draws no visible pixel with real transparency at rest; applying
#    the halfway material/colour track frame makes it draw with its real (partial) texture alpha.
#    The thumbnail pipeline now tries that real-alpha halfway frame before the ignore-alpha
#    opaque fallback, and the raster version is bumped so cached opaque thumbnails rebuild.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($null -eq ('DqixModelRasterizer' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}

# --- Downsample keeps a real pixel when the high-resolution frame had visible geometry ---
$downsample = [DqixModelRasterizer].GetMethod('Downsample', [Reflection.BindingFlags]'NonPublic,Static')
Assert 'Downsample method found for direct check' ($null -ne $downsample)
$source = New-Object DqixModelFrame(264, 264, 28, 32, 42)
$source.HasVisibleGeometry = $true
$i = (50 * 264 + 100) * 4
$source.Pixels[$i] = 45; $source.Pixels[$i + 1] = 35; $source.Pixels[$i + 2] = 30; $source.Pixels[$i + 3] = 255
$target = New-Object DqixModelFrame(44, 44, 28, 32, 42)
$invokeArgs = [object[]]@([DqixModelFrame]$source, [DqixModelFrame]$target, [int]6)
$null = $downsample.Invoke($null, $invokeArgs)
$found = $false
for ($p = 0; $p -lt $target.Pixels.Length; $p += 4) {
    if ($target.Pixels[$p] -ne 42 -or $target.Pixels[$p + 1] -ne 32 -or $target.Pixels[$p + 2] -ne 28) { $found = $true; break }
}
Assert 'A high-resolution visible pixel that averages to the background stays visible in the 44x44 frame' $found
$blankSource = New-Object DqixModelFrame(264, 264, 28, 32, 42)
$blankTarget = New-Object DqixModelFrame(44, 44, 28, 32, 42)
$blankArgs = [object[]]@([DqixModelFrame]$blankSource, [DqixModelFrame]$blankTarget, [int]6)
$null = $downsample.Invoke($null, $blankArgs)
$blankFound = $false
for ($p = 0; $p -lt $blankTarget.Pixels.Length; $p += 4) {
    if ($blankTarget.Pixels[$p] -ne 42 -or $blankTarget.Pixels[$p + 1] -ne 32 -or $blankTarget.Pixels[$p + 2] -ne 28) { $blankFound = $true; break }
}
Assert 'A frame with no visible geometry still downsamples to a blank background' (-not $blankFound)

# --- Real-alpha halfway frame for an all-NativeAlpha-0 effect ---
$run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-thumb-trans-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
try {
    $png = Join-Path $run 'fx.png'
    $bitmap = New-Object Drawing.Bitmap(4, 4, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    for ($y = 0; $y -lt 4; $y++) { for ($x = 0; $x -lt 4; $x++) { $bitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb(128, 255, 0, 0)) } }
    $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    $texture = [DqixModelTexture]::FromFile($png)

    $part = New-Object DqixModelPart
    $part.MaterialIndex = 0
    $part.MaterialName = 'fx'
    $part.TexturePath = $png
    $part.HasAlpha = $true
    $part.NativeAlpha = 0
    $part.BaseNativeAlpha = 0
    $part.DoubleSided = $true
    $part.Positions.Add((New-Object System.Windows.Media.Media3D.Point3D(-1, -1, 0)))
    $part.Positions.Add((New-Object System.Windows.Media.Media3D.Point3D(1, -1, 0)))
    $part.Positions.Add((New-Object System.Windows.Media.Media3D.Point3D(1, 1, 0)))
    $part.Positions.Add((New-Object System.Windows.Media.Media3D.Point3D(-1, 1, 0)))
    $part.UV.Add((New-Object System.Windows.Point(0, 0))); $part.UV.Add((New-Object System.Windows.Point(1, 0)))
    $part.UV.Add((New-Object System.Windows.Point(1, 1))); $part.UV.Add((New-Object System.Windows.Point(0, 1)))
    foreach ($idx in @(0, 1, 2, 0, 2, 3)) { $part.Indices.Add($idx) }
    $mesh = New-Object DqixModelMesh
    $mesh.ModelName = 'fx'
    $mesh.Parts.Add($part)
    $track = New-Object DqixModelMaterialTrack
    $track.Material = 'fx'; $track.Frames = 16; $track.UV = $false
    $diffuse = New-Object 'int[]' 16; $ambient = New-Object 'int[]' 16; $specular = New-Object 'int[]' 16
    $emission = New-Object 'int[]' 16; $alpha = New-Object 'int[]' 16
    for ($f = 0; $f -lt 16; $f++) {
        $diffuse[$f] = 0x7FFF; $ambient[$f] = 0x7FFF; $specular[$f] = 0; $emission[$f] = 0
        $alpha[$f] = if ($f -ge 8) { 31 } else { 0 }
    }
    $track.Channels = @($diffuse, $ambient, $specular, $emission, $alpha)
    $mesh.MaterialTracks.Add($track)

    $camera = [DqixModelThumbnailFraming]::Frame($mesh, [DqixModelThumbnailRecipe]::CanonicalYaw, [DqixModelThumbnailRecipe]::CanonicalPitch, 44, 44)
    $real = [DqixModelBrowser]::ThumbnailRasterOptions(44, 44)
    $real.FallbackIgnoreAlphaWhenBlank = $false
    $full = [DqixModelBrowser]::ThumbnailRasterOptions(44, 44)
    $resolve = [Func[DqixModelPart, DqixModelTexture]] { param($p) $texture }
    Assert 'Material frame fractions map 16 frames to 0, 7 and 12 (0%, 50%, 80%)' ([DqixModelSkin]::MaterialFrameAtFraction($mesh,0) -eq 0 -and [DqixModelSkin]::MaterialFrameAtFraction($mesh,0.5) -eq 7 -and [DqixModelSkin]::MaterialFrameAtFraction($mesh,0.8) -eq 12)
    [DqixModelSkin]::ApplyMaterialAnimation($mesh,12)
    $eightyFrame = New-Object DqixModelFrame(44, 44, $real.BackgroundR, $real.BackgroundG, $real.BackgroundB)
    $null = [DqixModelRasterizer]::Render($eightyFrame, $camera, $mesh.Parts, $resolve, $real, [Threading.CancellationToken]::None)
    Assert 'The 80% material frame draws visible pixels after earlier alpha-0 frames' ($eightyFrame.HasVisibleGeometry -and $mesh.Parts[0].NativeAlpha -eq 31)
    [DqixModelSkin]::RestoreMaterialBase($mesh)

    $restFrame = New-Object DqixModelFrame(44, 44, $real.BackgroundR, $real.BackgroundG, $real.BackgroundB)
    $null = [DqixModelRasterizer]::Render($restFrame, $camera, $mesh.Parts, $resolve, $real, [Threading.CancellationToken]::None)
    Assert 'All-NativeAlpha-0 effect draws no pixel at rest with real transparency' (-not $restFrame.HasVisibleGeometry)

    $restFallback = New-Object DqixModelFrame(44, 44, $full.BackgroundR, $full.BackgroundG, $full.BackgroundB)
    $null = [DqixModelRasterizer]::Render($restFallback, $camera, $mesh.Parts, $resolve, $full, [Threading.CancellationToken]::None)
    Assert 'Ignore-alpha fallback still draws the all-alpha-0 effect when no real frame shows pixels' $restFallback.HasVisibleGeometry

    [DqixModelSkin]::ApplyMaterialAnimation($mesh, 8)
    $halfFrame = New-Object DqixModelFrame(44, 44, $real.BackgroundR, $real.BackgroundG, $real.BackgroundB)
    $null = [DqixModelRasterizer]::Render($halfFrame, $camera, $mesh.Parts, $resolve, $real, [Threading.CancellationToken]::None)
    Assert 'Halfway material frame draws the effect with real transparency' ($halfFrame.HasVisibleGeometry -and $mesh.Parts[0].NativeAlpha -eq 31)
    $bg = $halfFrame.BackgroundR * 65536 + $halfFrame.BackgroundG * 256 + $halfFrame.BackgroundB
    $opaqueWhite = 255 * 65536 + 255 * 256 + 255
    $blended = $false
    for ($p = 0; $p -lt $halfFrame.Pixels.Length; $p += 4) {
        $value = $halfFrame.Pixels[$p + 2] * 65536 + $halfFrame.Pixels[$p + 1] * 256 + $halfFrame.Pixels[$p]
        if ($value -ne $bg -and $value -ne $opaqueWhite) { $blended = $true; break }
    }
    Assert 'Halfway effect pixels use the partial texture alpha (blended with the background)' $blended

    Assert 'Thumbnail raster version is bumped so cached opaque masters rebuild' ([DqixModelBrowser]::ThumbnailRasterVersion -eq 'dqix-model-raster-12')
    $defaultPose = [DqixThumbnailPoseChoice]::new()
    $monsterContext = [DqixModelContext]::new(); $monsterContext.Id = 'monster-stand-fixture'; $monsterContext.Source = 'data\pack_lv5\enemy.gp2 > z000a.mon > z000a.cchr > z000a.nsbmd'
    $monsterMaster = [DqixThumbnailIdentity]::Master($monsterContext, $defaultPose, [DqixThumbnailRenderOptions]::CanonicalMaster())
    $fractionMethod = [DqixThumbnailGenerator].GetMethod('ThumbnailFractions', [Reflection.BindingFlags]'NonPublic,Static')
    $fractions = @($fractionMethod.Invoke($null, @($monsterMaster.Pose)))
    Assert 'Verified nested enemy model masters choose Stand or Idle and sample only the first frame' ($monsterMaster.Pose.ClipPolicy -eq 'stand-else-idle' -and $monsterMaster.Pose.FramePolicy -eq 'first-frame' -and $fractions.Count -eq 1 -and $fractions[0] -eq 0.0)
    $transparent = New-Object DqixModelFrame(2, 1)
    $transparent.Pixels[0] = 25; $transparent.Pixels[1] = 50; $transparent.Pixels[2] = 75; $transparent.Pixels[3] = 128
    $straightAlpha = [DqixThumbnailGenerator].GetMethod('MakeStraightAlpha', [Reflection.BindingFlags]'NonPublic,Static')
    Assert 'Thumbnail alpha normalization helper is available' ($null -ne $straightAlpha)
    $straightArgs = [object[]]@($transparent.PSObject.BaseObject)
    $straightAlpha.Invoke($null, $straightArgs)
    Assert 'Transparent background stays clear and a half-alpha edge is converted to straight alpha without dark RGB' ($transparent.Pixels[3] -eq 128 -and $transparent.Pixels[0] -eq 50 -and $transparent.Pixels[1] -eq 100 -and $transparent.Pixels[2] -eq 149 -and $transparent.Pixels[4] -eq 0 -and $transparent.Pixels[7] -eq 0)
    Assert 'Default clip selection still returns rest when there is no clip' ([DqixModelSkin]::DefaultClipIndex($mesh) -eq -1 -and [DqixModelSkin]::DefaultClipIndex($null) -eq -1)
    $clipForDefault = New-Object DqixModelClip
    $clipForDefault.Name = 'fx'; $clipForDefault.Duration = 0.25
    $trackForDefault = New-Object DqixModelJointTrack
    $trackForDefault.Joint = 0; $trackForDefault.Times = [double[]]@(0, 0.05, 0.10, 0.15, 0.20)
    $trackForDefault.Frames = New-Object 'System.Windows.Media.Media3D.Matrix3D[]' 5
    $clipForDefault.Tracks.Add($trackForDefault)
    $mesh.Clips.Add($clipForDefault)
    Assert 'With a first clip, DefaultClipIndex selects clip 0 and ClipMaterialFrame follows its rate' ([DqixModelSkin]::DefaultClipIndex($mesh) -eq 0 -and [DqixModelSkin]::ClipMaterialFrame($clipForDefault, 0.10) -eq 2 -and [DqixModelSkin]::ClipMaterialFrame($clipForDefault, 9.0) -eq 4)
    $patternClip = New-Object DqixModelPatternClip
    $patternClip.Frames = 23
    $mesh.PatternClips.Add($patternClip)
    Assert 'MaterialFrameCount includes material tracks and pattern clips' ([DqixModelSkin]::MaterialFrameCount($mesh) -eq 23)
}
finally {
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output "PASS: $checks thumbnail transparency checks."
