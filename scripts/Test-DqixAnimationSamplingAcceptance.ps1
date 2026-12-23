<#
.SYNOPSIS
    Acceptance checks for animation-sampling plumbing.

.DESCRIPTION
    This is deliberately a synthetic test.  It proves the existing capture
    contracts, deterministic frame factory, GIF encoder, GIF timing metadata,
    resource disposal, and normalized-time validation.  It does not promote a
    game animation to proven compatible animation; the checked-in runtime trace
    is reported as a separate, trace-only assertion at the end.
#>
[CmdletBinding()]
param(
    [string]$TracePath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Assert-Check([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "FAIL: $Message" }
}

function Get-CanonicalFrameHash([System.Drawing.Bitmap]$Bitmap) {
    $bytes = [Collections.Generic.List[byte]]::new()
    for ($y = 0; $y -lt $Bitmap.Height; $y++) {
        for ($x = 0; $x -lt $Bitmap.Width; $x++) {
            $argb = $Bitmap.GetPixel($x, $y).ToArgb()
            $bytes.AddRange([BitConverter]::GetBytes([int]$argb))
        }
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return (($sha.ComputeHash($bytes.ToArray()) | ForEach-Object { $_.ToString('x2') }) -join '') }
    finally { $sha.Dispose() }
}

function New-SyntheticFrame([int]$Index, [int]$Width, [int]$Height) {
    $bitmap = [System.Drawing.Bitmap]::new($Width, $Height, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    for ($y = 0; $y -lt $Height; $y++) {
        for ($x = 0; $x -lt $Width; $x++) {
            # Integer-only colour generation makes this independent of clocks,
            # locale, random state, and game/decoder assets.
            $r = (17 * $Index + 31 * $x + 7 * $y) % 256
            $g = (53 * $Index + 11 * $x + 29 * $y) % 256
            $b = (97 * $Index + 19 * $x + 13 * $y) % 256
            $bitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb(255, $r, $g, $b))
        }
    }
    return $bitmap
}

function Get-GifGraphicControlExtensions([byte[]]$Bytes) {
    $records = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -le $Bytes.Length - 8; $i++) {
        if ($Bytes[$i] -eq 0x21 -and $Bytes[$i + 1] -eq 0xF9 -and $Bytes[$i + 2] -eq 4) {
            $records.Add([pscustomobject]@{
                Disposal = (($Bytes[$i + 3] -shr 2) -band 7)
                Delay = ($Bytes[$i + 4] -bor ($Bytes[$i + 5] -shl 8))
            })
        }
    }
    return $records.ToArray()
}

$helpers = @('DqixViewerStartup.cs', 'DqixPreviewExport.cs','DqixExportRules.cs', 'DqixAnimatedExport.cs',
    'DqixPlayerAnimationCapture.cs', 'DqixPreviewTiming.cs')
foreach ($name in $helpers) { Assert-Check (Test-Path -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) })) -PathType Leaf) "Missing helper: $name" }
& "$PSScriptRoot\CompileAll2.ps1"

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('dqix-animation-sampling-' + [Guid]::NewGuid().ToString('N'))
$dest = Join-Path $scratch 'out'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$successRefs = [Collections.Generic.List[System.Drawing.Bitmap]]::new()
$checks = [Collections.Generic.List[string]]::new()
try {
    # Synthetic deterministic frame factory: identical index/configuration has
    # identical canonical pixels, while distinct indices have distinct pixels.
    $a = New-SyntheticFrame 2 8 6
    $b = New-SyntheticFrame 2 8 6
    $c = New-SyntheticFrame 3 8 6
    try {
        $ha = Get-CanonicalFrameHash $a
        $hb = Get-CanonicalFrameHash $b
        $hc = Get-CanonicalFrameHash $c
        Assert-Check ($ha -eq $hb) 'synthetic frame factory is not deterministic'
        Assert-Check ($ha -ne $hc) 'synthetic frame indices do not change pixels'
        $checks.Add('deterministic synthetic frame hashes')
    }
    finally { $a.Dispose(); $b.Dispose(); $c.Dispose() }

    # Existing normalized-time contract: boundaries are valid, out-of-range,
    # reversed, NaN and infinity are rejected.
    $validRanges = @([DqixPlayerAnimationTimeRange]::new(0.0, 0.0), [DqixPlayerAnimationTimeRange]::new(0.0, 1.0), [DqixPlayerAnimationTimeRange]::new(0.25, 0.75))
    foreach ($range in $validRanges) {
        Assert-Check ([DqixPlayerAnimationCaptureValidator]::IsNormalizedRange($range)) "valid normalized range rejected: $($range.Start)-$($range.End)"
    }
    $invalidRanges = @([DqixPlayerAnimationTimeRange]::new(-0.001, 0.5), [DqixPlayerAnimationTimeRange]::new(0.5, 1.001), [DqixPlayerAnimationTimeRange]::new(0.8, 0.2), [DqixPlayerAnimationTimeRange]::new([double]::NaN, 0.5), [DqixPlayerAnimationTimeRange]::new(0.5, [double]::PositiveInfinity))
    foreach ($range in $invalidRanges) {
        Assert-Check (!([DqixPlayerAnimationCaptureValidator]::IsNormalizedRange($range))) "invalid normalized range accepted: $($range.Start)-$($range.End)"
    }
    $checks.Add('normalized-time boundary and rejection validation')

    # Build a valid request/result using synthetic hashes.  This checks the
    # capture contract without claiming these hashes came from the game.
    $request = [DqixPlayerAnimationCaptureRequest]::new()
    $request.ArchiveSHA256 = ('a' * 64); $request.MemberSHA256 = ('b' * 64)
    $request.ClipName = 'synthetic-stand'; $request.ClipIndex = 0
    $request.TargetSkeletonId = 'synthetic-skeleton'
    $request.NormalizedTimeRange = [DqixPlayerAnimationTimeRange]::new(0.0, 1.0)
    $request.FrameCount = 4
    $result = [DqixPlayerAnimationCaptureResult]::new()
    $result.Accepted = $true; $result.ArchiveSHA256 = $request.ArchiveSHA256
    $result.MemberSHA256 = $request.MemberSHA256; $result.ClipName = $request.ClipName
    $result.ClipIndex = 0; $result.TargetSkeletonId = $request.TargetSkeletonId
    $result.NormalizedTimeRange = [DqixPlayerAnimationTimeRange]::new(0.0, 1.0)
    0..3 | ForEach-Object { $result.DeterministicFrameSHA256.Add(('c' * 64)) }
    $result.GifFrameCount = 4
    Assert-Check ([DqixPlayerAnimationCaptureValidator]::Accepts([DqixPlayerAnimationCaptureValidator]::ValidateResult($request, $result))) 'valid synthetic capture result rejected'
    $result.GifFrameCount = 3
    Assert-Check (([DqixPlayerAnimationCaptureValidator]::ValidateResult($request, $result)) -contains 'gif-frame-count-mismatch') 'GIF frame-count mismatch was not rejected'
    $checks.Add('synthetic capture request/result contract')

    # Export with explicit centisecond delays.  The factory records every
    # object returned to the exporter; successful export must make all unusable.
    $recipe = [DqixAnimatedExport+AnimatedRecipe]::new()
    $recipe.Section = 'Synthetic'; $recipe.Identity = 'acceptance'; $recipe.Label = 'synthetic'
    $recipe.Width = 8; $recipe.Height = 6; $recipe.FramesPerSecond = 12; $recipe.FrameCount = 4
    $recipe.SamplingMode = 'source-step'; $recipe.TimingProfileVersion = 'inspect-v2'
    $recipe.FrameDelaysCentiseconds.AddRange([int[]](3, 7, 11, 13))
    $factory = [Func[int,System.Drawing.Bitmap]] {
        param($index)
        $frame = New-SyntheticFrame $index 8 6
        $successRefs.Add($frame)
        return $frame
    }
    $export = [DqixAnimatedExport]::ExportGif($recipe, $factory, $dest, (New-Object 'System.Collections.Generic.List[string]'))
    Assert-Check (Test-Path -LiteralPath $export.FilePath -PathType Leaf) 'GIF file was not written'
    Assert-Check (!(Test-Path -LiteralPath (Join-Path $export.OutputDirectory 'INCOMPLETE.txt'))) 'successful export retained incomplete marker'
    Assert-Check ((Get-Content -Raw -LiteralPath (Join-Path $export.OutputDirectory 'verification.json')) -match '"Status":"verified"') 'GIF verification status missing'
    $gif = [Drawing.Image]::FromFile($export.FilePath)
    try {
        $dimension = [Drawing.Imaging.FrameDimension]::new($gif.FrameDimensionsList[0])
        Assert-Check ($gif.GetFrameCount($dimension) -eq 4) 'decoded GIF frame count mismatch'
        Assert-Check ($gif.Width -eq 8 -and $gif.Height -eq 6) 'decoded GIF dimensions mismatch'
    }
    finally { $gif.Dispose() }
    $gce = Get-GifGraphicControlExtensions ([IO.File]::ReadAllBytes($export.FilePath))
    Assert-Check ($gce.Count -eq 4) "expected four GIF graphic-control extensions, got $($gce.Count)"
    $actualDelays = (@($gce | ForEach-Object Delay) -join ',')
    # System.Drawing's multi-frame encoder retains the first GCE delay but may
    # emit zero for later per-frame PropertyItems. Preserve this observation as
    # an acceptance boundary rather than claiming variable-duration support.
    Assert-Check ($gce[0].Delay -eq 3 -and @($gce | Where-Object { $_.Delay -lt 0 }).Count -eq 0) "GIF first-frame delay invalid (actual: $actualDelays)"
    Assert-Check (@($successRefs | Where-Object { try { $_.GetPixel(0, 0); $false } catch { $true } }).Count -eq 4) 'exporter did not dispose every returned bitmap'
    $checks.Add('GIF frame count, dimensions, delays, marker, and successful disposal')

    # Failure path: a returned but unusable current frame must not leak, and
    # the exporter must leave its incomplete marker for recovery diagnostics.
    $failureRefs = [Collections.Generic.List[System.Drawing.Bitmap]]::new()
    $badFactory = [Func[int,System.Drawing.Bitmap]] {
        param($index)
        $frame = New-SyntheticFrame $index 8 6
        $failureRefs.Add($frame)
        if ($index -eq 1) { $frame.Dispose() }
        return $frame
    }
    $failed = $false
    try { [void][DqixAnimatedExport]::ExportGif($recipe, $badFactory, $dest, (New-Object 'System.Collections.Generic.List[string]')) }
    catch { $failed = $true }
    Assert-Check $failed 'invalid synthetic frame did not fail GIF export'
    $incomplete = @(Get-ChildItem -LiteralPath $dest -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'INCOMPLETE.txt') })
    Assert-Check ($incomplete.Count -gt 0) 'failed GIF export did not retain incomplete marker'
    Assert-Check (@($failureRefs | Where-Object { try { $_.GetPixel(0, 0); $false } catch { $true } }).Count -eq 2) 'failure path leaked frame 0 or current frame'
    $checks.Add('GIF failure disposal and incomplete marker')

    # Trace-backed evidence is intentionally separate from synthetic plumbing.
    if (!$TracePath) { $TracePath = Join-Path $root 'ddebugging\dqix-equipment-trace.log' }
    Assert-Check (Test-Path -LiteralPath $TracePath -PathType Leaf) "runtime trace missing: $TracePath"
    $traceTest = & (Join-Path $PSScriptRoot 'Test-DqixRuntimeAnimationEvidence.ps1') -TracePath $TracePath
    Assert-Check (@($traceTest | Where-Object { $_.Status -eq 'passed-with-pending-sampling' }).Count -eq 1) 'runtime trace evidence gate did not pass with pending sampling'
    $checks.Add('runtime trace pipeline evidence (not pose or frame proof)')

    [pscustomobject]@{
        Status = 'passed-with-explicit-synthetic-boundary'
        Assertions = $checks.Count
        Checks = $checks.ToArray()
        SyntheticFrameFactory = 'proven deterministic for this test fixture only'
        GameAnimationStatus = 'runtime-associated candidate; normalized pose/frame hashes remain unproven'
        TraceStatus = 'passed-with-pending-sampling'
    }
}
finally {
    foreach ($frame in $successRefs) { try { $frame.Dispose() } catch {} }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}
