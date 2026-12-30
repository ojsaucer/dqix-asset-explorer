# Focused headless test for the active-clip per-part alpha fallback in DqixModelBrowser.
# Uses synthetic textures and geometry; it does not open the Explorer or read a ROM.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($null -eq ('DqixModelBrowser' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase

$run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-clip-alpha-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    Write-Host "PASS: $Name"
}
function IsBackground([DqixModelFrame]$Frame, [int]$Offset) {
    return $Frame.Pixels[$Offset] -eq $Frame.BackgroundB -and $Frame.Pixels[$Offset + 1] -eq $Frame.BackgroundG -and $Frame.Pixels[$Offset + 2] -eq $Frame.BackgroundR
}
try {
    $alphaTexturePath = Join-Path $run 'part-alpha.png'
    $blankTexturePath = Join-Path $run 'part-alpha-zero.png'
    $alphaBitmap = New-Object Drawing.Bitmap(4, 4, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $blankBitmap = New-Object Drawing.Bitmap(4, 4, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        for ($y = 0; $y -lt 4; $y++) { for ($x = 0; $x -lt 4; $x++) {
            $alphaBitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb(128, 255, 0, 0))
            $blankBitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb(0, 0, 255, 0))
        } }
        $alphaBitmap.Save($alphaTexturePath, [Drawing.Imaging.ImageFormat]::Png)
        $blankBitmap.Save($blankTexturePath, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $alphaBitmap.Dispose(); $blankBitmap.Dispose() }

    $parts = [Collections.Generic.List[DqixModelPart]]::new()
    foreach ($spec in @(@{ X0=-1.8; X1=-0.2; Texture=$alphaTexturePath }, @{ X0=0.2; X1=1.8; Texture=$blankTexturePath })) {
        $part = [DqixModelPart]::new()
        $part.MaterialName = [IO.Path]::GetFileNameWithoutExtension($spec.Texture)
        $part.TexturePath = $spec.Texture
        $part.HasAlpha = $true
        $part.NativeAlpha = 31
        $part.DoubleSided = $true
        $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($spec.X0, -1, 0))
        $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($spec.X1, -1, 0))
        $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($spec.X1, 1, 0))
        $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($spec.X0, 1, 0))
        $part.UV.Add([Windows.Point]::new(0, 0)); $part.UV.Add([Windows.Point]::new(1, 0))
        $part.UV.Add([Windows.Point]::new(1, 1)); $part.UV.Add([Windows.Point]::new(0, 1))
        foreach ($index in @(0, 1, 2, 0, 2, 3)) { $part.Indices.Add($index) }
        $parts.Add($part)
    }

    $cache = [Collections.Generic.Dictionary[string,DqixModelTexture]]::new([StringComparer]::OrdinalIgnoreCase)
    $cache[$alphaTexturePath] = [DqixModelTexture]::FromFile($alphaTexturePath)
    $cache[$blankTexturePath] = [DqixModelTexture]::FromFile($blankTexturePath)
    $resolve = [Func[DqixModelPart,DqixModelTexture]] { param($part) $cache[$part.TexturePath] }
    $options = [DqixModelRasterOptions]::new()
    $options.TwoSided = $false; $options.HonorDoubleSided = $true; $options.FallbackTwoSidedWhenBlank = $true
    $options.FallbackIgnoreAlphaWhenBlank = $false
    $camera = [DqixModelCamera]::new()
    $camera.Center = [Windows.Media.Media3D.Point3D]::new(0, 0, 0); $camera.Radius = 2; $camera.Yaw = 0.5; $camera.Pitch = 0.15
    $camera.Fit(128.0 / 96.0)

    $before = [DqixModelFrame]::new(128, 96, 28, 32, 42)
    $null = [DqixModelRasterizer]::Render($before, $camera, $parts, $resolve, $options, [Threading.CancellationToken]::None)
    $perPartBefore = @()
    foreach ($part in $parts) {
        $frame = [DqixModelFrame]::new(128, 96, 28, 32, 42)
        $null = [DqixModelRasterizer]::Render($frame, $camera, [Collections.Generic.List[DqixModelPart]]::new([DqixModelPart[]]@($part)), $resolve, $options, [Threading.CancellationToken]::None)
        $count = 0
        for ($pixel = 0; $pixel -lt ($frame.Width * $frame.Height); $pixel++) { if (-not (IsBackground $frame ($pixel * 4))) { $count++ } }
        $perPartBefore += $count
    }

    $browser = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([DqixModelBrowser])
    $browserType = [DqixModelBrowser]
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    $browserType.GetField('raster', $flags).SetValue($browser, $options)
    $browserType.GetField('textureByPath', $flags).SetValue($browser, $cache)
    $browserType.GetField('clipPartScratch', $flags).SetValue($browser, [Collections.Generic.List[DqixModelPart]]::new(1))
    $mesh = [DqixModelMesh]::new(); foreach ($part in $parts) { $mesh.Parts.Add($part) }
    $clip = [DqixModelClip]::new(); $clip.Name = 'clip-active'; $clip.Duration = 1.0; $mesh.Clips.Add($clip)
    $result = [DqixModelResult]::new(); $result.Mesh = $mesh
    $browserType.GetField('<CurrentResult>k__BackingField', $flags).SetValue($browser, $result)
    $browserType.GetField('clipIndex', $flags).SetValue($browser, 0)
    $after = [DqixModelFrame]::new(128, 96, 28, 32, 42)
    $renderCurrent = $browserType.GetMethod('RenderCurrent', $flags)
    if ($null -eq $renderCurrent) { throw 'RenderCurrent method was not found.' }
    $null = $renderCurrent.Invoke($browser, [object[]]@($after, $camera, $parts))

    $addedPixels = 0; $changedBaselinePixels = 0; $visibleBefore = 0; $visibleAfter = 0; $partialAlphaPixels = 0
    for ($pixel = 0; $pixel -lt ($before.Width * $before.Height); $pixel++) {
        $offset = $pixel * 4
        $beforeBackground = IsBackground $before $offset
        $afterBackground = IsBackground $after $offset
        if (-not $beforeBackground) { $visibleBefore++ }
        if (-not $afterBackground) { $visibleAfter++ }
        if ($beforeBackground -and -not $afterBackground) { $addedPixels++ }
        if (-not $beforeBackground -and ($before.Pixels[$offset] -ne $after.Pixels[$offset] -or $before.Pixels[$offset + 1] -ne $after.Pixels[$offset + 1] -or $before.Pixels[$offset + 2] -ne $after.Pixels[$offset + 2])) { $changedBaselinePixels++ }
        if (-not $beforeBackground -and $before.Pixels[$offset + 2] -lt 250) { $partialAlphaPixels++ }
    }
    Write-Output ('Before clip retry: part0={0} px, part1={1} px; total={2} px' -f $perPartBefore[0], $perPartBefore[1], $visibleBefore)
    Write-Output ('After clip retry: added={0} px, total={1} px, changed original visible pixels={2}' -f $addedPixels, $visibleAfter, $changedBaselinePixels)
    Assert 'A textured part with real-alpha pixels remains visible before retry' ($perPartBefore[0] -gt 0)
    Assert 'An alpha-zero part has no pixels in the real-alpha pass' ($perPartBefore[1] -eq 0)
    Assert 'The alpha-zero part gains visible pixels in the active clip path' ($addedPixels -gt 0)
    Assert 'The active clip path preserves the already-visible real-alpha part' ($changedBaselinePixels -eq 0 -and $partialAlphaPixels -gt 0)
    Write-Output '4 focused clip per-part alpha assertions passed.'
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse }
}
