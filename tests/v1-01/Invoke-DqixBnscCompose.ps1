# Compose this game's own screen files (.bnsc + .bncg + .bncl) into a PNG.
#
# Layouts from the DQIX wiki, Menu-Backgrounds.md (confirmed there on 690 screens):
#   .bncg  CHAR, u16 count, u16 width, u16 height, u16 depth word (0x7C00 4bpp / 0x7C01 8bpp),
#          u32 size, tiles (32 bytes 4bpp, 64 bytes 8bpp), low nibble is the left pixel.
#   .bncl  PALT, u32 unknown, u32 size, colors BGR555 from 0x0C.
#   .bnsc  SCRN, u16 width, u16 height, u16 depth flag, u16 unknown, u32 size, u16 entries row by row.
#   entry  tile bits 0-9, hflip bit 10, vflip bit 11, palette bits 12-15.
# Index 0 is drawn black: on the DS it is the backdrop, and a transparent hole would hide a real bug.
param(
    [string]$Pac = '',
    [string]$Screen = '',
    [string]$Out = '',
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data'),
    [switch]$All,
    [string]$OutDir = '',
    [string]$ExportRoot = ''
)
$ErrorActionPreference = 'Stop'

# The PAC reader lives in the shared helpers.
if (-not ('DqixGraphics' -as [type])) {
    Push-Location (Join-Path $PSScriptRoot '..\..')
    try { . .\scripts\CompileAll2.ps1 | Out-Null } finally { Pop-Location }
}

Add-Type -ReferencedAssemblies 'System.Drawing' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

public sealed class BnImage
{
    public int Width, Height;
    public Bitmap Bitmap;
    public string Error;
    public int Tiles, Flips, Banks;
}

public static class BnCompose
{
    static int U16(byte[] b, int p) { if (p + 2 > b.Length) throw new InvalidOperationException("range"); return b[p] | (b[p + 1] << 8); }
    static uint U32(byte[] b, int p) { if (p + 4 > b.Length) throw new InvalidOperationException("range"); return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24)); }

    public static BnImage Compose(byte[] chars, byte[] palette, byte[] screen)
    {
        BnImage result = new BnImage();
        try
        {
            if (Encoding.ASCII.GetString(chars, 0, 4) != "CHAR") throw new InvalidOperationException("no CHAR");
            if (Encoding.ASCII.GetString(palette, 0, 4) != "PALT") throw new InvalidOperationException("no PALT");
            if (Encoding.ASCII.GetString(screen, 0, 4) != "SCRN") throw new InvalidOperationException("no SCRN");

            int tiles = U16(chars, 4), cw = U16(chars, 6), ch = U16(chars, 8), depth = U16(chars, 10);
            int charSize = (int)U32(chars, 12);
            bool eight = (depth & 1) != 0;
            int tileBytes = eight ? 64 : 32;
            if (tiles * tileBytes != charSize) throw new InvalidOperationException("CHAR size " + charSize + " != " + tiles + " tiles");
            if (16 + charSize > chars.Length) throw new InvalidOperationException("CHAR runs past the file");
            if (cw * ch != tiles) throw new InvalidOperationException("CHAR " + cw + "x" + ch + " != " + tiles + " tiles");

            int colors = (int)(U32(palette, 8) / 2);
            if (colors <= 0 || colors > 256 || 12 + colors * 2 > palette.Length) throw new InvalidOperationException("PALT colors " + colors);

            int w = U16(screen, 4), h = U16(screen, 6), flag = U16(screen, 8);
            int entrySize = (int)U32(screen, 12);
            if (w <= 0 || h <= 0 || w > 256 || h > 256) throw new InvalidOperationException("SCRN size " + w + "x" + h);
            if (entrySize != w * h * 2 || 16 + entrySize > screen.Length) throw new InvalidOperationException("SCRN entries");

            result.Width = w * 8; result.Height = h * 8;
            Bitmap bitmap = new Bitmap(result.Width, result.Height, PixelFormat.Format32bppRgb);
            for (int t = 0; t < w * h; t++)
            {
                int entry = U16(screen, 16 + t * 2);
                int tile = entry & 1023;
                bool hflip = (entry & 1024) != 0, vflip = (entry & 2048) != 0;
                int bank = (entry >> 12) & 15;
                if (tile >= tiles) throw new InvalidOperationException("tile " + tile + " >= " + tiles);
                if (bank * 16 >= colors && !eight) throw new InvalidOperationException("palette bank " + bank + " >= " + (colors / 16));
                if (hflip || vflip) result.Flips++;
                result.Tiles++;
                int ox = (t % w) * 8, oy = (t / w) * 8;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        int sx = hflip ? 7 - x : x, sy = vflip ? 7 - y : y;
                        int at = 16 + tile * tileBytes + sy * (eight ? 8 : 4) + (eight ? sx : sx / 2);
                        int index = eight ? chars[at] : ((chars[at] >> ((sx & 1) * 4)) & 15);
                        int color = eight ? index : bank * 16 + index;
                        bitmap.SetPixel(ox + x, oy + y, index == 0 || color >= colors ? Color.Black : FromBgr555(U16(palette, 12 + color * 2)));
                    }
            }
            result.Bitmap = bitmap;
        }
        catch (Exception error) { result.Error = error.Message; }
        return result;
    }

    static Color FromBgr555(int value)
    {
        int r = (value & 31) * 255 / 31, g = ((value >> 5) & 31) * 255 / 31, b = ((value >> 10) & 31) * 255 / 31;
        return Color.FromArgb(r, g, b);
    }
}
'@

# Accept a PAC path plus a member name, or a direct file triple.
function Find-Members {
    param([string]$PacPath, [string]$ScreenName)
    $entries = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes($PacPath))
    $scr = $entries | Where-Object { $_.Name -eq $ScreenName }
    if (-not $scr) { throw "no member $ScreenName in $PacPath" }
    $stem = [IO.Path]::GetFileNameWithoutExtension($ScreenName)
    # Same stem first, then the largest CHAR in the pack, as the published note does.
    $chars = $entries | Where-Object { $_.Name -like '*.bncg' }
    $pal = $entries | Where-Object { $_.Name -like '*.bncl' }
    $char = $chars | Where-Object { $_.Name -eq ($stem + '.bncg') } | Select-Object -First 1
    if (-not $char) { $char = $chars | Sort-Object { $_.Data.Length } -Descending | Select-Object -First 1 }
    $p = $pal | Where-Object { $_.Name -eq ($stem + '.bncl') } | Select-Object -First 1
    if (-not $p) { $p = $pal | Sort-Object { $_.Data.Length } -Descending | Select-Object -First 1 }
    return @{ Screen = $scr[0]; Char = $char; Pal = $p }
}

if ($All) {
    if (-not $OutDir -and -not $ExportRoot) { throw "-All needs -OutDir or -ExportRoot" }
    if ($OutDir -and -not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }
    $ok = 0; $fail = 0; $failures = New-Object System.Collections.ArrayList; $flips = 0; $pacs = 0
    $manifest = New-Object System.Collections.ArrayList
    $exportDir = ''
    if ($ExportRoot) {
        # One folder per run, never an existing one, and never a real workspace.
        $exportDir = Join-Path $ExportRoot ('screens-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
        New-Item -ItemType Directory -Path $exportDir -Force | Out-Null
        $OutDir = $exportDir
    }
    # '$pac' would collide with the -Pac parameter: PowerShell names are case-insensitive.
    foreach ($file in Get-ChildItem $Root -Recurse -Filter '*.pac') {
        $pacs++
        $entries = $null
        try { $entries = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes($file.FullName)) } catch { if (-not $script:firstError) { $script:firstError = $file.Name + ': ' + $_.Exception.Message }; continue }
        foreach ($scr in ($entries | Where-Object { $_.Data.Length -ge 16 -and [Text.Encoding]::ASCII.GetString($_.Data, 0, 4) -eq 'SCRN' })) {
            $stem = [IO.Path]::GetFileNameWithoutExtension($scr.Name)
            $chars = $entries | Where-Object { $_.Name -like '*.bncg' }
            $pal = $entries | Where-Object { $_.Name -like '*.bncl' }
            $char = $chars | Where-Object { $_.Name -eq ($stem + '.bncg') } | Select-Object -First 1
            if (-not $char) { $char = $chars | Sort-Object { $_.Data.Length } -Descending | Select-Object -First 1 }
            $p = $pal | Where-Object { $_.Name -eq ($stem + '.bncl') } | Select-Object -First 1
            if (-not $p) { $p = $pal | Sort-Object { $_.Data.Length } -Descending | Select-Object -First 1 }
            if (-not $char) { $fail++; [void]$failures.Add("$($file.Name)/$($scr.Name): missing CHAR"); continue }
            if (-not $p) { $fail++; [void]$failures.Add("$($file.Name)/$($scr.Name): missing PALT"); continue }
            $image = [BnCompose]::Compose($char.Data, $p.Data, $scr.Data)
            if ($image.Error) { $fail++; [void]$failures.Add("$($file.Name)/$($scr.Name): $($image.Error)"); continue }
            $png = Join-Path $OutDir ($file.BaseName + '__' + $scr.Name + '.png')
            $image.Bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
            $image.Bitmap.Dispose()
            if ($exportDir) {
                $hash = (Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash.ToLowerInvariant()
                [void]$manifest.Add([pscustomobject]@{
                    pac = $file.Name
                    screen = $scr.Name
                    screenSha256 = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($scr.Data)).Replace('-', '').ToLowerInvariant()
                    chars = $char.Name
                    charsSha256 = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($char.Data)).Replace('-', '').ToLowerInvariant()
                    palette = $p.Name
                    paletteSha256 = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($p.Data)).Replace('-', '').ToLowerInvariant()
                    png = [IO.Path]::GetFileName($png)
                    pngSha256 = $hash
                    width = $image.Width
                    height = $image.Height
                    flippedTiles = $image.Flips
                })
            }
            $ok++; $flips += $image.Flips
        }
    }
    Write-Host "scanned $pacs PACs; composed $ok, failed $fail, screens using flip bits: $flips"
    if ($script:firstError) { Write-Host ("first read error: " + $script:firstError) }
    if ($exportDir) {
        $manifestPath = Join-Path $exportDir 'manifest.json'
        $summary = [pscustomobject]@{
            tool = 'Invoke-DqixBnscCompose.ps1'
            written = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')
            screens = $ok
            failed = $fail
            flippedTiles = $flips
            items = $manifest
        }
        $summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
        Write-Host ("export " + $exportDir)
        Write-Host ("manifest " + $manifestPath)
    }
    $failures | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" }
    return
}

if (-not $Pac -or -not $Screen) { throw "need -Pac and -Screen, or -All" }
$m = Find-Members -PacPath $Pac -ScreenName $Screen
if (-not $m.Char) { throw "no .bncg in the pack" }
if (-not $m.Pal) { throw "no .bncl in the pack" }
$img = [BnCompose]::Compose($m.Char.Data, $m.Pal.Data, $m.Screen.Data)
if ($img.Error) { throw ("compose failed: " + $img.Error) }
if (-not $Out) { $Out = Join-Path $env:TEMP ([IO.Path]::GetFileNameWithoutExtension($Screen) + '.png') }
$img.Bitmap.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
Write-Host ("composed " + $img.Width + "x" + $img.Height + " -> " + $Out + " (tiles " + $img.Tiles + ", flips " + $img.Flips + ", char " + $m.Char.Name + ", pal " + $m.Pal.Name + ")")
