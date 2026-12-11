# Compose a .spr frame into a PNG.
#
# Layout from the DQIX wiki, Sprites.md (confirmed on 1,314 of 1,316 sheets):
#   u16 frame count, u16 version (3)
#   per frame: u16 width, u16 height, u16 part count, u16 zero
#     per part: s16 x, s16 y, u16 width power, u16 height power (size = 8 << power)
#               4bpp pixels, one row at a time, low nibble is the left pixel
#   then u32 palette count and that many BGR555 colours; index 0 is transparent
#   then the animation names and records (not read here)
param(
    [string]$File = '',
    [string]$Out = '',
    [int]$Frame = 0,
    [int]$Scale = 8,
    [switch]$All,
    [string]$OutDir = '',
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\ani'
)
$ErrorActionPreference = 'Stop'

Add-Type -ReferencedAssemblies 'System.Drawing' -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;

public sealed class SprImage
{
    public int Width, Height, Frames, Parts, Colors;
    public Bitmap Bitmap;
    public string Error;
}

public static class SprCompose
{
    static int U16(byte[] b, int p) { if (p + 2 > b.Length) throw new InvalidOperationException("range at " + p); return b[p] | (b[p + 1] << 8); }
    static uint U32(byte[] b, int p) { if (p + 4 > b.Length) throw new InvalidOperationException("range at " + p); return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24)); }
    static Color FromBgr555(int v)
    {
        return Color.FromArgb((v & 31) * 255 / 31, ((v >> 5) & 31) * 255 / 31, ((v >> 10) & 31) * 255 / 31);
    }

    public static SprImage Read(byte[] b, int frameWanted)
    {
        SprImage result = new SprImage();
        try
        {
            int frames = U16(b, 0), version = U16(b, 2);
            if (version != 3) throw new InvalidOperationException("version " + version);
            result.Frames = frames;
            if (frames < 1 || frames > 4096) throw new InvalidOperationException("frame count " + frames);
            int p = 4;
            int width = 0, height = 0, parts = 0, partsAt = 0;
            for (int f = 0; f < frames; f++)
            {
                int w = U16(b, p), h = U16(b, p + 2), count = U16(b, p + 4);
                int zero = U16(b, p + 6);
                if (zero != 0) throw new InvalidOperationException("frame " + f + " word 6 is " + zero);
                if (w <= 0 || h <= 0 || w > 512 || h > 512) throw new InvalidOperationException("frame size " + w + "x" + h);
                if (frameWanted == f) { width = w; height = h; parts = count; partsAt = p + 8; }
                p += 8;
                for (int i = 0; i < count; i++)
                {
                    if (p + 8 > b.Length) throw new InvalidOperationException("part head at " + p);
                    int pw = 8 << U16(b, p + 4), ph = 8 << U16(b, p + 6);
                    if (U16(b, p + 4) > 6 || U16(b, p + 6) > 6) throw new InvalidOperationException("part size power");
                    int bytes = pw * ph / 2;
                    if (p + 8 + bytes > b.Length) throw new InvalidOperationException("part pixels at " + p);
                    p += 8 + bytes;
                }
            }
            int paletteCount = (int)U32(b, p);
            if (paletteCount < 1 || paletteCount > 256) throw new InvalidOperationException("palette count " + paletteCount);
            if (p + 4 + paletteCount * 2 > b.Length) throw new InvalidOperationException("palette range");
            int paletteAt = p + 4;
            result.Colors = paletteCount;

            if (width == 0) throw new InvalidOperationException("frame " + frameWanted + " not found");
            result.Width = width; result.Height = height; result.Parts = parts;
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            int q = partsAt;
            for (int i = 0; i < parts; i++)
            {
                int x = (short)U16(b, q), y = (short)U16(b, q + 2);
                int pw = 8 << U16(b, q + 4), ph = 8 << U16(b, q + 6);
                int data = q + 8;
                for (int py = 0; py < ph; py++)
                    for (int px = 0; px < pw; px++)
                    {
                        int at = data + py * (pw / 2) + px / 2;
                        int index = (b[at] >> ((px & 1) * 4)) & 15;
                        int dx = x + px, dy = y + py;
                        if (dx < 0 || dy < 0 || dx >= width || dy >= height) continue;
                        if (index == 0 || index >= paletteCount) { bitmap.SetPixel(dx, dy, Color.Transparent); continue; }
                        bitmap.SetPixel(dx, dy, FromBgr555(U16(b, paletteAt + index * 2)));
                    }
                q = data + pw * ph / 2;
            }
            result.Bitmap = bitmap;
        }
        catch (Exception error) { result.Error = error.Message; }
        return result;
    }

}
'@

if ($All) {
    if ($OutDir -and -not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }
    $ok = 0; $bad = 0; $frames = 0; $failures = New-Object System.Collections.ArrayList
    foreach ($spr in Get-ChildItem $Root -Filter '*.spr') {
        $bytes = [IO.File]::ReadAllBytes($spr.FullName)
        $image = [SprCompose]::Read($bytes, 0)
        if ($image.Error) { $bad++; [void]$failures.Add($spr.Name + ': ' + $image.Error); continue }
        $frames += $image.Frames
        if ($OutDir) {
            $view = New-Object System.Drawing.Bitmap ($image.Width * $Scale), ($image.Height * $Scale), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($view)
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
            $g.Clear([System.Drawing.Color]::FromArgb(40, 40, 40))
            $g.DrawImage($image.Bitmap, 0, 0, $image.Width * $Scale, $image.Height * $Scale)
            $g.Dispose()
            $view.Save((Join-Path $OutDir ($spr.BaseName + '.png')), [System.Drawing.Imaging.ImageFormat]::Png)
            $view.Dispose()
        }
        $image.Bitmap.Dispose()
        $ok++
    }
    Write-Host "composed $ok sheets, failed $bad, frames seen $frames"
    $failures | Select-Object -First 10 | ForEach-Object { Write-Host "  $_" }
    return
}

$bytes = [IO.File]::ReadAllBytes($File)
$image = [SprCompose]::Read($bytes, $Frame)
if ($image.Error) { throw ("compose failed: " + $image.Error) }
if (-not $Out) { $Out = Join-Path $env:TEMP ([IO.Path]::GetFileNameWithoutExtension($File) + '.png') }

$big = New-Object System.Drawing.Bitmap ($image.Width * $Scale), ($image.Height * $Scale), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($big)
$graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$graphics.Clear([System.Drawing.Color]::FromArgb(40, 40, 40))
$graphics.DrawImage($image.Bitmap, 0, 0, $image.Width * $Scale, $image.Height * $Scale)
$graphics.Dispose()
$big.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$big.Dispose(); $image.Bitmap.Dispose()
Write-Host ("frame " + $Frame + " " + $image.Width + "x" + $image.Height + " parts " + $image.Parts + " colors " + $image.Colors + " frames " + $image.Frames + " -> " + $Out)
