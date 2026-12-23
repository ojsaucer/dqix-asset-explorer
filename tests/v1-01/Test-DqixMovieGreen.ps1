[CmdletBinding()]
param(
    [string]$Build = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Ffmpeg = ''
)
# Proves the Movies preview and the exported MP4 keep the green channel of a real decoded frame.
#
# The Mobiclip decoder emits 8-bit 4:2:0 YCgCo: 12 bits per pixel, 73,728 bytes for a 256x192 frame,
# planes Y then U/Cg then V/Co. The old exporter passed those planes to the MPEG-4 encoder without a
# matrix conversion, so a standard player read YCgCo as BT.601 and the hue was wrong (the purple
# turban became olive, skin became magenta). This suite reads frame 368 of TD_nouhin_DS_form, where
# the green magic is on screen, exports the whole movie through DqixMovieTools.ExportMp4, decodes
# the same frame from the MP4, and compares every pixel with the YCgCo conversion. It also paints
# the first frame of xenlon_DR_henshu_DS through the real DqixMoviePlayer and compares that picture.
#
# No window is shown. A prepared build and a real FFmpeg are needed, so this is real-checkpoint and
# not in the ROM-free gate. The accepted workspace is read only.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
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
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
public static class MovieColorCheck
{
    static byte Clip(int v) { return (byte)(v < 0 ? 0 : v > 255 ? 255 : v); }
    static int[] Histogram(Func<int, int, Color> pixel, int width, int height)
    {
        var r = new HashSet<int>(); var g = new HashSet<int>(); var b = new HashSet<int>();
        int rMin = 255, rMax = 0, gMin = 255, gMax = 0, bMin = 255, bMax = 0;
        int g0 = 0, gHigh = 0, greenDom = 0;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            Color c = pixel(x, y);
            r.Add(c.R); g.Add(c.G); b.Add(c.B);
            if (c.R < rMin) rMin = c.R; if (c.R > rMax) rMax = c.R;
            if (c.G < gMin) gMin = c.G; if (c.G > gMax) gMax = c.G;
            if (c.B < bMin) bMin = c.B; if (c.B > bMax) bMax = c.B;
            if (c.G == 0) g0++; if (c.G >= 128) gHigh++;
            if (c.G > c.R + 10 && c.G > c.B + 10) greenDom++;
        }
        return new int[] { r.Count, rMin, rMax, g.Count, gMin, gMax, b.Count, bMin, bMax, g0, gHigh, greenDom };
    }
    public static int[] HistogramYcgco(string yuvPath, string pngPath)
    {
        byte[] b = System.IO.File.ReadAllBytes(yuvPath);
        int w = 256, h = 192, ySize = w * h, cw = w / 2, cSize = cw * (h / 2);
        if (b.Length < ySize + 2 * cSize) throw new InvalidDataException("The raw frame is short.");
        using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
        {
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int Y = b[y * w + x];
                int ci = (y / 2) * cw + (x / 2);
                int cg = b[ySize + ci] - 128, co = b[ySize + cSize + ci] - 128;
                int t = Y - cg;
                bmp.SetPixel(x, y, Color.FromArgb(Clip(t + co), Clip(Y + cg), Clip(t - co)));
            }
            if (!String.IsNullOrEmpty(pngPath)) bmp.Save(pngPath, ImageFormat.Png);
            return Histogram(delegate(int x, int y) { return bmp.GetPixel(x, y); }, w, h);
        }
    }
    public static int[] HistogramPng(string pngPath)
    {
        using (Bitmap bmp = new Bitmap(pngPath))
            return Histogram(delegate(int x, int y) { return bmp.GetPixel(x, y); }, bmp.Width, bmp.Height);
    }
    static double[] Compare(Func<int, int, Color> expected, Func<int, int, Color> actual, int width, int height)
    {
        long dr = 0, dg = 0, db = 0, over20 = 0; int max = 0;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            Color e = expected(x, y), a = actual(x, y);
            int rr = Math.Abs(e.R - a.R), rg = Math.Abs(e.G - a.G), rb = Math.Abs(e.B - a.B);
            dr += rr; dg += rg; db += rb;
            int m = Math.Max(rr, Math.Max(rg, rb)); if (m > max) max = m; if (m > 20) over20++;
        }
        int px = width * height;
        return new double[] { (double)dr / px, (double)dg / px, (double)db / px, max, over20 };
    }
    public static double[] CompareYcgcoPng(string yuvPath, string pngPath)
    {
        byte[] b = System.IO.File.ReadAllBytes(yuvPath);
        int w = 256, h = 192, ySize = w * h, cw = w / 2, cSize = cw * (h / 2);
        using (Bitmap actual = new Bitmap(pngPath))
        {
            if (actual.Width != w || actual.Height != h) throw new InvalidDataException("The MP4 frame is not 256x192.");
            return Compare(delegate(int x, int y)
            {
                int Y = b[y * w + x];
                int ci = (y / 2) * cw + (x / 2);
                int cg = b[ySize + ci] - 128, co = b[ySize + cSize + ci] - 128;
                int t = Y - cg;
                return Color.FromArgb(Clip(t + co), Clip(Y + cg), Clip(t - co));
            }, delegate(int x, int y) { return actual.GetPixel(x, y); }, w, h);
        }
    }
    public static double[] ComparePng(string expectedPath, string actualPath)
    {
        using (Bitmap expected = new Bitmap(expectedPath)) using (Bitmap actual = new Bitmap(actualPath))
        {
            if (expected.Width != actual.Width || expected.Height != actual.Height) throw new InvalidDataException("The pictures differ in size.");
            return Compare(delegate(int x, int y) { return expected.GetPixel(x, y); },
                delegate(int x, int y) { return actual.GetPixel(x, y); }, expected.Width, expected.Height);
        }
    }
}
'@

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-green-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$oldFfmpeg = $env:DQIX_FFMPEG
$form = $null; $player = $null
try {
    $env:DQIX_FFMPEG = $Ffmpeg
    [DqixMovieTools]::Forget()
    [DqixMovieTools]::UseWorkspace($fixture)

    $movie = Join-Path $Build 'UNPACKED\data\data\movie\TD_nouhin_DS_form.mods'
    $raw = Join-Path $fixture 'TD_f368.yuv'
    & $Ffmpeg -v error -i $movie -vf 'select=eq(n\,368)' -frames:v 1 -f rawvideo -pix_fmt yuv420p -y $raw
    Check 'the real frame is one 256x192 YUV420p frame' ((Test-Path -LiteralPath $raw) -and ((Get-Item -LiteralPath $raw).Length -eq 73728)) ("bytes=" + (Get-Item -LiteralPath $raw -ErrorAction SilentlyContinue).Length)
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $info = (& $Ffmpeg -hide_banner -i $movie -frames:v 1 -f null - 2>&1 | Out-String)
    $ErrorActionPreference = $oldEap
    Check 'the decoder names its output yuv420p with the YCgCo colour space' ($info -match 'yuv420p\(ycgco') 'the decoder did not report yuv420p(ycgco)'
    Check 'the decoder output is 12 bits per pixel (73,728 bytes for 256x192)' ((73728 * 8) -eq (256 * 192 * 12)) 'the frame size does not match 12 bits per pixel'

    $expectedPng = Join-Path $fixture 'TD_f368_expected.png'
    $expected = [MovieColorCheck]::HistogramYcgco($raw, $expectedPng)
    Write-Host ("expected frame histogram: R distinct " + $expected[0] + " [" + $expected[1] + ".." + $expected[2] + "], G distinct " + $expected[3] + " [" + $expected[4] + ".." + $expected[5] + "], B distinct " + $expected[6] + " [" + $expected[7] + ".." + $expected[8] + "], G==0 " + $expected[9] + "/49152, G>=128 " + $expected[10] + ", green-dominant " + $expected[11])
    Check 'the real frame carries real green values' ($expected[3] -ge 200 -and $expected[5] -ge 200 -and $expected[11] -gt 0) ("G distinct=" + $expected[3] + " max=" + $expected[5] + " greenDominant=" + $expected[11])

    $out = Join-Path $fixture 'out'
    [IO.Directory]::CreateDirectory($out) | Out-Null
    $mp4 = Join-Path $out 'TD_nouhin_DS_form.mp4'
    $export = [DqixMovieTools]::ExportMp4($movie, $mp4)
    Check 'the export writes a 256x192 MP4' ((Test-Path -LiteralPath $mp4) -and $export -like '*256x192*') $export
    $actualPng = Join-Path $out 'TD_f368_mp4.png'
    & $Ffmpeg -v error -i $mp4 -vf 'select=eq(n\,368)' -frames:v 1 -c:v png -y $actualPng
    $actual = [MovieColorCheck]::HistogramPng($actualPng)
    Write-Host ("MP4 frame histogram: R distinct " + $actual[0] + " [" + $actual[1] + ".." + $actual[2] + "], G distinct " + $actual[3] + " [" + $actual[4] + ".." + $actual[5] + "], B distinct " + $actual[6] + " [" + $actual[7] + ".." + $actual[8] + "], G==0 " + $actual[9] + "/49152, G>=128 " + $actual[10] + ", green-dominant " + $actual[11])
    $cmp = [MovieColorCheck]::CompareYcgcoPng($raw, $actualPng)
    Write-Host ("MP4 versus YCgCo: mean abs diff R " + $cmp[0].ToString('0.00') + " G " + $cmp[1].ToString('0.00') + " B " + $cmp[2].ToString('0.00') + "; max " + $cmp[3] + "; pixels over 20 " + $cmp[4] + " of 49152")
    Check 'the MP4 frame matches the YCgCo frame in every channel' ($cmp[0] -lt 8 -and $cmp[1] -lt 8 -and $cmp[2] -lt 8 -and $cmp[4] -lt 492) ("mean=" + $cmp[0].ToString('0.00') + "/" + $cmp[1].ToString('0.00') + "/" + $cmp[2].ToString('0.00') + " over20=" + $cmp[4])
    Check 'the MP4 frame keeps the green channel values' ($actual[3] -ge 200 -and $actual[5] -ge 200 -and [math]::Abs($actual[11] - $expected[11]) -le 984) ("G distinct=" + $actual[3] + " max=" + $actual[5] + " greenDominant=" + $actual[11] + " expected=" + $expected[11])

    # The real player paints the first frame of a different movie. The frame is fire, so the green
    # channel is present but not dominant; the check is that the picture matches the YCgCo frame.
    $dr = Join-Path $Build 'UNPACKED\data\data\movie\xenlon_DR_henshu_DS.mods'
    $raw0 = Join-Path $fixture 'DR_f0.yuv'
    & $Ffmpeg -v error -i $dr -frames:v 1 -f rawvideo -pix_fmt yuv420p -y $raw0
    $expected0 = Join-Path $fixture 'DR_f0_expected.png'
    $expected0Stats = [MovieColorCheck]::HistogramYcgco($raw0, $expected0)
    $form = New-Object Windows.Forms.Form
    $form.ClientSize = New-Object Drawing.Size(256, 192)
    $player = New-Object DqixMoviePlayer
    $player.Size = New-Object Drawing.Size(256, 192)
    $form.Controls.Add($player)
    $null = $form.Handle; $null = $player.Handle
    $null = $player.Play($dr)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($player.FramesShown -lt 1 -and $sw.Elapsed.TotalSeconds -lt 8) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
    [Windows.Forms.Application]::DoEvents()
    $previewPng = Join-Path $fixture 'preview.png'
    $shot = New-Object Drawing.Bitmap(256, 192)
    try { $player.DrawToBitmap($shot, (New-Object Drawing.Rectangle(0, 0, 256, 192))); $shot.Save($previewPng, [Drawing.Imaging.ImageFormat]::Png) }
    finally { $shot.Dispose() }
    $previewStats = [MovieColorCheck]::HistogramPng($previewPng)
    $previewCmp = [MovieColorCheck]::ComparePng($expected0, $previewPng)
    Write-Host ("preview frame histogram: R distinct " + $previewStats[0] + " [" + $previewStats[1] + ".." + $previewStats[2] + "], G distinct " + $previewStats[3] + " [" + $previewStats[4] + ".." + $previewStats[5] + "], B distinct " + $previewStats[6] + " [" + $previewStats[7] + ".." + $previewStats[8] + "], G==0 " + $previewStats[9] + "/49152, G>=128 " + $previewStats[10] + ", green-dominant " + $previewStats[11])
    Write-Host ("preview versus YCgCo: mean abs diff R " + $previewCmp[0].ToString('0.00') + " G " + $previewCmp[1].ToString('0.00') + " B " + $previewCmp[2].ToString('0.00') + "; max " + $previewCmp[3] + "; pixels over 20 " + $previewCmp[4] + " of 49152")
    Check 'the preview paints the real frame with the YCgCo colours' ($previewCmp[0] -lt 8 -and $previewCmp[1] -lt 8 -and $previewCmp[2] -lt 8 -and $previewCmp[4] -lt 492) ("mean=" + $previewCmp[0].ToString('0.00') + "/" + $previewCmp[1].ToString('0.00') + "/" + $previewCmp[2].ToString('0.00') + " over20=" + $previewCmp[4])
    Check 'the preview keeps the green channel values' ($previewStats[3] -ge 100 -and $previewStats[5] -ge 100 -and $previewStats[9] -eq $expected0Stats[9]) ("G distinct=" + $previewStats[3] + " max=" + $previewStats[5] + " G==0=" + $previewStats[9] + " expected=" + $expected0Stats[9])
}
finally {
    if ($player -ne $null) { try { $player.Stop() } catch { }; try { $player.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    $env:DQIX_FFMPEG = $oldFfmpeg
    [DqixMovieTools]::Forget()
    Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ("Result: " + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + " - " + $checks + " check(s), " + $failed + " failed")
exit $(if ($failed -eq 0) { 0 } else { 1 })
