[CmdletBinding()]
param(
    [string]$Build = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Ffmpeg = ''
)
# Proves the exported MP4 decodes to the same picture the preview paints, and proves the export
# has an explicit scaled choice that keeps 4:3.
#
# The reference frame is frame 0 of xenlon_DR_henshu_DS, painted by the real DqixMoviePlayer.
# The movie is exported through DqixMovieTools.ExportMp4, then the written MP4 is decoded by FFmpeg
# back to RGB. The comparison is against the decoded file, never against the frame before encoding.
# A player that assumes BT.601 for standard-definition MPEG-4 is simulated with the BT.601 matrix;
# that is the fallback a normal player uses when it ignores a colour tag. The threshold is 4.0 per
# channel: a correct matrix measures about 2.2-2.5 mean with q:v 3, while the old BT.709 stream
# decoded as BT.601 measures about 5.0-6.6.
#
# No window is shown. A prepared build and a real FFmpeg are needed, so this is real-checkpoint and
# not in the ROM-free gate. The accepted workspace is read only.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$DqixCompileExtras = @('src\DqixDesktop\Shell\MovieListing.cs', 'src\DqixDesktop\Shell\MoviesPage.cs', 'src\DqixDesktop\Shell\DqixThemedSplit.cs')
. .\scripts\CompileAll2.ps1 | Out-Null

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) }
    else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

if (-not (Test-Path -LiteralPath $Build)) {
    Write-Host ("NOT RUN: the accepted clean reference build is not on this machine: " + $Build)
    Write-Host 'Pass -Build <prepared build folder> to run these checks.'
    exit 2
}
if ([string]::IsNullOrEmpty($Ffmpeg)) { $Ffmpeg = $env:DQIX_FFMPEG }
if ([string]::IsNullOrEmpty($Ffmpeg)) { $Ffmpeg = Join-Path $root 'tools\ffmpeg\ffmpeg.exe' }
if (-not (Test-Path -LiteralPath $Ffmpeg)) {
    Write-Host ("NOT RUN: no FFmpeg was named. Set DQIX_FFMPEG or pass -Ffmpeg <ffmpeg.exe>.")
    exit 2
}
$Ffmpeg = [IO.Path]::GetFullPath($Ffmpeg)

Add-Type -ReferencedAssemblies System.Drawing, System.Core -TypeDefinition @'
using System;
using System.Drawing;
using System.IO;
public static class MovieExportCheck
{
    public static double[] ComparePngRgb(string pngPath, string rgbPath)
    {
        byte[] rgb = File.ReadAllBytes(rgbPath);
        using (Bitmap bmp = new Bitmap(pngPath))
        {
            int w = 256, h = 192;
            if (bmp.Width != w || bmp.Height != h || rgb.Length != w * h * 3) throw new InvalidDataException("The comparison pictures differ in size.");
            long dr = 0, dg = 0, db = 0, over20 = 0;
            int max = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                Color c = bmp.GetPixel(x, y);
                int i = (y * w + x) * 3;
                int rr = Math.Abs(c.R - rgb[i]), rg = Math.Abs(c.G - rgb[i + 1]), rb = Math.Abs(c.B - rgb[i + 2]);
                dr += rr; dg += rg; db += rb;
                int m = Math.Max(rr, Math.Max(rg, rb));
                if (m > max) max = m;
                if (m > 20) over20++;
            }
            int px = w * h;
            return new double[] { (double)dr / px, (double)dg / px, (double)db / px, max, over20 };
        }
    }
    public static double[] CompareNearest(string nativeRgb, string largeRgb)
    {
        byte[] n = File.ReadAllBytes(nativeRgb), u = File.ReadAllBytes(largeRgb);
        int nw = 256, nh = 192, W = 768, H = 576;
        if (n.Length != nw * nh * 3 || u.Length != W * H * 3) throw new InvalidDataException("The upscale pictures differ in size.");
        long diff = 0, total = W * H;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            int i = (y * W + x) * 3;
            int ni = ((y / 3) * nw + (x / 3)) * 3;
            int rr = Math.Abs(n[ni] - u[i]), rg = Math.Abs(n[ni + 1] - u[i + 1]), rb = Math.Abs(n[ni + 2] - u[i + 2]);
            if (Math.Max(rr, Math.Max(rg, rb)) > 8) diff++;
        }
        return new double[] { diff, total };
    }
}
'@

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-export-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$oldFfmpeg = $env:DQIX_FFMPEG
$form = $null; $player = $null; $pageForm = $null; $page = $null
try {
    $env:DQIX_FFMPEG = $Ffmpeg
    [DqixMovieTools]::Forget()
    [DqixMovieTools]::UseWorkspace($fixture)

    $movie = Join-Path $Build 'UNPACKED\data\data\movie\xenlon_DR_henshu_DS.mods'
    $previewPng = Join-Path $fixture 'preview_f0.png'
    $form = New-Object Windows.Forms.Form
    $form.ClientSize = New-Object Drawing.Size(256, 192)
    $player = New-Object DqixMoviePlayer
    $player.Size = New-Object Drawing.Size(256, 192)
    $form.Controls.Add($player)
    $null = $form.Handle; $null = $player.Handle
    $null = $player.Play($movie)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($player.FramesShown -lt 1 -and $sw.Elapsed.TotalSeconds -lt 8) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
    [Windows.Forms.Application]::DoEvents()
    $shot = New-Object Drawing.Bitmap(256, 192)
    try { $player.DrawToBitmap($shot, (New-Object Drawing.Rectangle(0, 0, 256, 192))); $shot.Save($previewPng, [Drawing.Imaging.ImageFormat]::Png) }
    finally { $shot.Dispose() }
    Check 'the real preview painted its first frame' ($player.FramesShown -ge 1 -and (Test-Path -LiteralPath $previewPng)) ("frames=" + $player.FramesShown)

    $out = Join-Path $fixture 'out'
    [IO.Directory]::CreateDirectory($out) | Out-Null
    $mp4 = Join-Path $out 'xenlon_DR_henshu_DS.mp4'
    $export = [DqixMovieTools]::ExportMp4($movie, $mp4)
    Check 'the default export writes a 256x192 MP4' ((Test-Path -LiteralPath $mp4) -and $export -like '*256x192*') $export

    $defaultRgb = Join-Path $out 'f0_tags_honored.rgb'
    $fallbackRgb = Join-Path $out 'f0_player_bt601.rgb'
    & $Ffmpeg -v error -i $mp4 -frames:v 1 -pix_fmt rgb24 -f rawvideo -y $defaultRgb
    & $Ffmpeg -v error -i $mp4 -vf 'scale=in_color_matrix=bt601:in_range=tv' -frames:v 1 -pix_fmt rgb24 -f rawvideo -y $fallbackRgb
    $cmpDefault = [MovieExportCheck]::ComparePngRgb($previewPng, $defaultRgb)
    $cmpFallback = [MovieExportCheck]::ComparePngRgb($previewPng, $fallbackRgb)
    Write-Host ("decoded MP4 (tags honored) versus preview: mean abs diff R " + $cmpDefault[0].ToString('0.00') + " G " + $cmpDefault[1].ToString('0.00') + " B " + $cmpDefault[2].ToString('0.00') + "; max " + $cmpDefault[3] + "; over 20 " + $cmpDefault[4] + "/49152")
    Write-Host ("decoded MP4 (player BT.601 fallback) versus preview: mean abs diff R " + $cmpFallback[0].ToString('0.00') + " G " + $cmpFallback[1].ToString('0.00') + " B " + $cmpFallback[2].ToString('0.00') + "; max " + $cmpFallback[3] + "; over 20 " + $cmpFallback[4] + "/49152")
    Check 'the decoded MP4 matches the preview within mean 4.0 per channel' ($cmpDefault[0] -le 4.0 -and $cmpDefault[1] -le 4.0 -and $cmpDefault[2] -le 4.0) ("mean=" + $cmpDefault[0].ToString('0.00') + "/" + $cmpDefault[1].ToString('0.00') + "/" + $cmpDefault[2].ToString('0.00'))
    Check 'the decoded MP4 also matches the preview when a player uses BT.601' ($cmpFallback[0] -le 4.0 -and $cmpFallback[1] -le 4.0 -and $cmpFallback[2] -le 4.0) ("mean=" + $cmpFallback[0].ToString('0.00') + "/" + $cmpFallback[1].ToString('0.00') + "/" + $cmpFallback[2].ToString('0.00'))

    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $info = (& $Ffmpeg -hide_banner -i $mp4 -frames:v 1 -f null - 2>&1 | Out-String)
    $ErrorActionPreference = $oldEap
    Check 'the MP4 tags its colour as limited-range BT.601 (smpte170m)' ($info -match 'yuv420p\(tv, smpte170m\)' -and $info -match '256x192') 'the stream was not described as yuv420p(tv, smpte170m), 256x192'

    $largeMethod = $null
    foreach ($method in [DqixMovieTools].GetMethods([Reflection.BindingFlags]'Public,Static')) {
        if ($method.Name -ne 'ExportMp4') { continue }
        $params = $method.GetParameters()
        if ($params.Count -eq 3 -and $params[2].ParameterType.IsEnum) { $largeMethod = $method; break }
    }
    Check 'the exporter offers a scaled output choice' ($largeMethod -ne $null) 'no ExportMp4 overload takes an export size enum'
    if ($largeMethod -ne $null) {
        $largeValue = [Enum]::Parse($largeMethod.GetParameters()[2].ParameterType, 'Large')
        $largeMp4 = Join-Path $out 'xenlon_DR_henshu_DS_768.mp4'
        $callArgs = New-Object object[] 3
        $callArgs[0] = [string]$movie; $callArgs[1] = [string]$largeMp4; $callArgs[2] = $largeValue
        $largeExport = [string]$largeMethod.Invoke($null, $callArgs)
        Check 'the scaled export writes 768x576 and says so' ((Test-Path -LiteralPath $largeMp4) -and $largeExport -like '*768x576*') $largeExport
        $oldEap = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $largeInfo = (& $Ffmpeg -hide_banner -i $largeMp4 -frames:v 1 -f null - 2>&1 | Out-String)
        $ErrorActionPreference = $oldEap
        Check 'the 768x576 export stays 4:3 and keeps the BT.601 tag' ($largeInfo -match '768x576' -and $largeInfo -match 'DAR 4:3' -and $largeInfo -match 'yuv420p\(tv, smpte170m\)') 'the scaled stream was not 768x576, DAR 4:3, yuv420p(tv, smpte170m)'
        $largeRgb = Join-Path $out 'f0_768.rgb'
        & $Ffmpeg -v error -i $largeMp4 -frames:v 1 -pix_fmt rgb24 -f rawvideo -y $largeRgb
        $largeBytes = (Get-Item -LiteralPath $largeRgb).Length
        Check 'the 768x576 output has 9 times the pixels of 256x192' ($largeBytes -eq (768 * 576 * 3)) ("bytes=" + $largeBytes)
        $smooth = [MovieExportCheck]::CompareNearest($defaultRgb, $largeRgb)
        $fraction = $smooth[0] / $smooth[1]
        Write-Host ("scaled versus nearest 3x: " + $smooth[0] + "/" + $smooth[1] + " pixels differ by over 8 (" + $fraction.ToString('0.0%') + ")")
        Check 'the scaled output is interpolated, not a nearest 3x copy' ($fraction -gt 0.01) ("diff=" + $fraction.ToString('0.0%'))
    }

    # The page exposes the export size selector and defaults to 256x192.
    $pageForm = New-Object Windows.Forms.Form
    $pageForm.ClientSize = New-Object Drawing.Size(1200, 800)
    $page = New-Object Dqix.Working.MoviesPage
    $pageForm.Controls.Add($page)
    $null = $pageForm.Handle; $null = $page.Handle
    $page.PerformLayout()
    $exportSize = $page.Controls.Find('MovieExportSize', $true)
    Check 'the Movies page has an export size selector' ($exportSize.Length -eq 1) ("found=" + $exportSize.Length)
    if ($exportSize.Length -eq 1) {
        $selector = $exportSize[0]
        Check 'the export selector offers 256x192 and 768x576, defaulting to 256x192' ($selector.Items.Count -eq 2 -and $selector.Items[0] -eq '256x192' -and $selector.Items[1] -eq '768x576' -and $selector.SelectedIndex -eq 0) (($selector.Items | ForEach-Object { [string]$_ }) -join ',' + " selected=" + $selector.SelectedIndex)
    }
}
finally {
    if ($player -ne $null) { try { $player.Stop() } catch { }; try { $player.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    if ($page -ne $null) { try { $page.Dispose() } catch { } }
    if ($pageForm -ne $null) { try { $pageForm.Dispose() } catch { } }
    $env:DQIX_FFMPEG = $oldFfmpeg
    [DqixMovieTools]::Forget()
    Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ("Result: " + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + " - " + $checks + " check(s), " + $failed + " failed")
exit $(if ($failed -eq 0) { 0 } else { 1 })
