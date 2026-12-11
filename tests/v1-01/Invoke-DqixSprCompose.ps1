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
    [switch]$Animations,
    [string]$Sheet = '',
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

public sealed class SprAnimation
{
    public string Name;
    public int[] Order, Duration, Frame;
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

    // Draws one frame index on a transparent canvas.
    public static Bitmap ReadFrame(byte[] b, int wanted)
    {
        int frames = U16(b, 0);
        int p = 4, atW = 0, atH = 0, parts = 0, partsAt = 0;
        for (int f = 0; f < frames; f++)
        {
            int w = U16(b, p), h = U16(b, p + 2), count = U16(b, p + 4);
            if (f == wanted) { atW = w; atH = h; parts = count; partsAt = p + 8; }
            p += 8;
            for (int i = 0; i < count; i++) { int pw = 8 << U16(b, p + 4), ph = 8 << U16(b, p + 6); p += 8 + pw * ph / 2; }
        }
        int count2 = 0, palAt = 0;
        {
            int q = 4;
            for (int f = 0; f < frames; f++)
            {
                int c = U16(b, q + 4); q += 8;
                for (int i = 0; i < c; i++) { int pw = 8 << U16(b, q + 4), ph = 8 << U16(b, q + 6); q += 8 + pw * ph / 2; }
            }
            count2 = (int)U32(b, q); palAt = q + 4;
        }
        Bitmap bitmap = new Bitmap(atW, atH, PixelFormat.Format32bppArgb);
        int r = partsAt;
        for (int i = 0; i < parts; i++)
        {
            int x = (short)U16(b, r), y = (short)U16(b, r + 2);
            int pw = 8 << U16(b, r + 4), ph = 8 << U16(b, r + 6), data = r + 8;
            for (int py = 0; py < ph; py++)
                for (int px = 0; px < pw; px++)
                {
                    int index = (b[data + py * (pw / 2) + px / 2] >> ((px & 1) * 4)) & 15;
                    int dx = x + px, dy = y + py;
                    if (dx < 0 || dy < 0 || dx >= atW || dy >= atH) continue;
                    if (index != 0 && index < count2) bitmap.SetPixel(dx, dy, FromBgr555(U16(b, palAt + index * 2)));
                }
            r = data + pw * ph / 2;
        }
        return bitmap;
    }

    // Names live in fixed slots after the palette; the record area is found by walking from every
    // even start and keeping the run that ends exactly at the end of file with frames in range.
    // The slot size then falls out as (records start - names start) / record count.
    public static System.Collections.Generic.List<SprAnimation> Animations(byte[] b)
    {
        var list = new System.Collections.Generic.List<SprAnimation>();
        int frames = U16(b, 0);
        int q = 4;
        for (int f = 0; f < frames; f++)
        {
            int c = U16(b, q + 4); q += 8;
            for (int i = 0; i < c; i++) { int pw = 8 << U16(b, q + 4), ph = 8 << U16(b, q + 6); q += 8 + pw * ph / 2; }
        }
        int colors = (int)U32(b, q);
        int names = q + 4 + colors * 2;
        for (int start = names; start + 8 <= b.Length; start += 2)
        {
            var trial = new System.Collections.Generic.List<SprAnimation>();
            int p = start;
            bool ok = true;
            while (p < b.Length)
            {
                if (p + 4 > b.Length) { ok = false; break; }
                uint stepsWord = U32(b, p);
                if (stepsWord < 1 || stepsWord > 64 || p + 4 + (int)stepsWord * 12 > b.Length) { ok = false; break; }
                int steps = (int)stepsWord;
                SprAnimation a = new SprAnimation();
                a.Order = new int[steps]; a.Duration = new int[steps]; a.Frame = new int[steps];
                for (int i = 0; i < steps; i++)
                {
                    a.Order[i] = (int)U32(b, p + 4 + i * 4);
                    a.Duration[i] = (int)U32(b, p + 4 + steps * 4 + i * 4);
                    a.Frame[i] = (int)U32(b, p + 4 + steps * 8 + i * 4);
                    if (a.Frame[i] < 0 || a.Frame[i] >= frames) { ok = false; break; }
                    if (a.Order[i] < 0 || a.Order[i] >= steps) { ok = false; break; }
                }
                if (!ok) break;
                trial.Add(a);
                p += 4 + steps * 12;
            }
            // A few sheets end with a small trailing word; allow up to 16 bytes past the last record.
            if (!ok || trial.Count == 0 || p > b.Length || b.Length - p > 16) continue;
            // Names are NUL-separated slots laid over a longer string, so the region holds the
            // real names plus fragments of that string. Keep name-shaped tokens only, and require
            // exactly as many as there are records: that is the check, not an assumed slot size.
            var tokens = new System.Collections.Generic.List<string>();
            System.Text.StringBuilder word = new System.Text.StringBuilder();
            for (int at = names; at < start; at++)
            {
                byte v = b[at];
                bool nameChar = (v >= 'a' && v <= 'z') || (v >= '0' && v <= '9') || v == '_';
                if (nameChar) { word.Append((char)v); continue; }
                if (word.Length > 0)
                {
                    string t = word.ToString();
                    if ((t.Length >= 4 && t.IndexOf('_') > 0) || t == "tsuboware" || t == "taruware") tokens.Add(t);
                    word.Clear();
                }
            }
            if (word.Length > 0)
            {
                string t = word.ToString();
                if ((t.Length >= 4 && t.IndexOf('_') > 0) || t == "tsuboware" || t == "taruware") tokens.Add(t);
            }
            if (tokens.Count != trial.Count) continue;
            for (int i = 0; i < trial.Count; i++) trial[i].Name = tokens[i];
            list = trial;
            break;
        }
        return list;
    }

    static string EncodingName(byte[] b, int at, int slot)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < slot && at + i < b.Length; i++)
        {
            byte v = b[at + i];
            if (v == 0) break;
            if (v < 0x20 || v > 0x7e) break;
            text.Append((char)v);
        }
        return text.ToString();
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

if ($Animations) {
    $bytes = [IO.File]::ReadAllBytes($File)
    $list = [SprCompose]::Animations($bytes)
    $frameCount = $bytes[0] -bor ($bytes[1] -shl 8)
    Write-Host ("${File}: frames $frameCount, animations " + $list.Count)
    foreach ($a in $list) {
        $loop = 'yes'
        for ($i = 0; $i -lt $a.Order.Count; $i++) {
            $next = if ($i -lt $a.Order.Count - 1) { $i + 1 } else { 0 }
            if ($a.Order[$i] -ne $next) { $loop = 'no' }
        }
        Write-Host ("  {0,-14} steps {1,2} order [{2}] duration [{3}] frames [{4}] self-loop {5}" -f $a.Name, $a.Order.Count, ($a.Order -join ','), ($a.Duration -join ','), ($a.Frame -join ','), $loop)
    }
    return
}

if ($Sheet) {
    $bytes = [IO.File]::ReadAllBytes($File)
    $indices = $Sheet.Split(',') | ForEach-Object { [int]$_.Trim() }
    $images = @()
    foreach ($index in $indices) { $images += ,([SprCompose]::ReadFrame($bytes, $index)) }
    $cellW = ($images | ForEach-Object { $_.Width } | Measure-Object -Maximum).Maximum
    $cellH = ($images | ForEach-Object { $_.Height } | Measure-Object -Maximum).Maximum
    $big = New-Object System.Drawing.Bitmap (($cellW + 2) * $images.Count * $Scale), (($cellH + 2) * $Scale), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($big)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $g.Clear([System.Drawing.Color]::FromArgb(40, 40, 40))
    for ($i = 0; $i -lt $images.Count; $i++) {
        $g.DrawImage($images[$i], $i * ($cellW + 2) * $Scale, 0, $images[$i].Width * $Scale, $images[$i].Height * $Scale)
        $images[$i].Dispose()
    }
    $g.Dispose()
    if (-not $Out) { $Out = Join-Path $env:TEMP 'sheet.png' }
    $big.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
    $big.Dispose()
    Write-Host ("sheet " + ($indices -join ',') + " -> " + $Out)
    return
}

if ($All) {
    if ($OutDir -and -not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }
    $ok = 0; $bad = 0; $frames = 0; $failures = New-Object System.Collections.ArrayList
    foreach ($spr in Get-ChildItem $Root -Recurse -Filter '*.spr') {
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
