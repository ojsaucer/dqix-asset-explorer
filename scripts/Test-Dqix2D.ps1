<#
.SYNOPSIS
Runs dependency-free pixel, parser, provenance and sample tests under TEST_2D.
.DESCRIPTION
Does not read TEXTURE_EXPORT or modify original assets. Test fixtures are removed
on success; helpful PNGs, CSV reports and the assertion summary remain in a fresh
TEST_2D run directory. Run with Windows PowerShell:
  powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-Dqix2D.ps1
Add -AllOriginalSprites to parse every .spr under UNPACKED\data, writing only an
audit CSV (no additional PNGs). The seven local sample inputs are exported separately.
#>
[CmdletBinding()]
param([switch]$AllOriginalSprites)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('DqixGraphics' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs') -ReferencedAssemblies System.Drawing
}
$run = Join-Path (Join-Path $PSScriptRoot 'TEST_2D') ('run_' + [Guid]::NewGuid().ToString('N'))
$fixtures = Join-Path $run 'fixtures'
[IO.Directory]::CreateDirectory($fixtures) | Out-Null
$results = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition) {
    if (-not $condition) { throw "FAIL: $name" }
    $results.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function Reject([string]$testName, [scriptblock]$body) {
    $rejected = $false
    try { & $body | Out-Null } catch { $rejected = $true }
    Assert $testName $rejected
}
function W16([byte[]]$bytes, [int]$offset, [int]$value) {
    $bytes[$offset] = $value -band 255; $bytes[$offset + 1] = ($value -shr 8) -band 255
}
function W32([byte[]]$bytes, [int]$offset, [long]$value) {
    for ($i = 0; $i -lt 4; $i++) { $bytes[$offset + $i] = ($value -shr ($i * 8)) -band 255 }
}
function Magic([byte[]]$bytes, [string]$name) {
    [Text.Encoding]::ASCII.GetBytes($name).CopyTo($bytes, 0)
}
function Make-Sprite([int]$count = 1) {
    $bytes = New-Object byte[] (4 + $count * 48 + 4 + 6)
    W16 $bytes 0 $count; W16 $bytes 2 3
    for ($f = 0; $f -lt $count; $f++) {
        $o = 4 + $f * 48
        W16 $bytes $o 8; W16 $bytes ($o + 2) 8; W16 $bytes ($o + 4) 1
        $bytes[$o + 16] = 0x21
        $bytes[$o + 17] = 0xf0
    }
    $o = 4 + $count * 48
    W32 $bytes $o 3
    W16 $bytes ($o + 4) 0x7fff
    W16 $bytes ($o + 6) 0x801f
    W16 $bytes ($o + 8) 0x03e0
    return ,$bytes
}
function Make-Tiles([int]$bits = 4) {
    $bytes = New-Object byte[] (16 + $bits * 8)
    Magic $bytes 'CHAR'; W16 $bytes 4 1; W16 $bytes 6 1; W16 $bytes 8 1
    W16 $bytes 10 $(if ($bits -eq 4) { 0x7c00 } else { 0x7c01 })
    W32 $bytes 12 ($bits * 8)
    if ($bits -eq 4) { $bytes[16] = 0x21; $bytes[47] = 0x30 }
    else { $bytes[16] = 1; $bytes[17] = 2; $bytes[79] = 3 }
    return ,$bytes
}
function Make-Palette {
    $bytes = New-Object byte[] 524
    Magic $bytes 'PALT'; W32 $bytes 8 512
    W16 $bytes 12 0x7fff
    W16 $bytes 14 0x001f; W16 $bytes 16 0x03e0; W16 $bytes 18 0x7c00
    W16 $bytes 44 0x7fff; W16 $bytes 46 0x7c00
    return ,$bytes
}
function Make-Screen([int]$entry = 0) {
    $bytes = New-Object byte[] 18
    Magic $bytes 'SCRN'; W16 $bytes 4 1; W16 $bytes 6 1; W32 $bytes 12 2; W16 $bytes 16 $entry
    return ,$bytes
}
function Make-Nitro([string]$magic, $blocks) {
    $size = 16
    foreach ($block in $blocks) { $size += 8 + $block.Data.Length }
    $bytes = New-Object byte[] $size
    Magic $bytes $magic; W16 $bytes 4 0xfeff; W16 $bytes 6 0x100
    W32 $bytes 8 $size; W16 $bytes 12 16; W16 $bytes 14 $blocks.Count
    $offset = 16
    foreach ($block in $blocks) {
        [Text.Encoding]::ASCII.GetBytes($block.Name).CopyTo($bytes, $offset)
        W32 $bytes ($offset + 4) ($block.Data.Length + 8)
        $block.Data.CopyTo($bytes, $offset + 8)
        $offset += 8 + $block.Data.Length
    }
    return ,$bytes
}
function Make-Ncgr([int]$bits = 4, [bool]$linear = $false, [int]$width = 1, [int]$height = 1) {
    $body = New-Object byte[] (24 + $width * $height * $bits * 8)
    W16 $body 0 $height; W16 $body 2 $width; W32 $body 4 $(if ($bits -eq 4) { 3 } else { 4 })
    W32 $body 12 ([int]$linear); W32 $body 16 ($body.Length - 24); W32 $body 20 24
    if ($bits -eq 4) { $body[24] = 0x21 } else { $body[24] = 1; $body[25] = 2 }
    return ,(Make-Nitro 'RGCN' @([pscustomobject]@{ Name = 'RAHC'; Data = $body }))
}
function Make-Nclr([int]$bits = 4, [int[]]$banks = @(0, 3), [bool]$sparse = $true, [bool]$extended = $false) {
    $bankColors = 1 -shl $bits
    $body = New-Object byte[] (16 + $banks.Count * $bankColors * 2)
    W32 $body 0 $(if ($bits -eq 4) { 3 } else { 4 })
    W32 $body 4 ([int]$extended); W32 $body 8 ($body.Length - 16); W32 $body 12 16
    for ($b = 0; $b -lt $banks.Count; $b++) {
        $offset = 16 + $b * $bankColors * 2
        W16 $body $offset 0x7fff
        W16 $body ($offset + 2) $(if ($b -eq 0) { 0x1f } else { 0x7c00 })
        W16 $body ($offset + 4) 0x03e0; W16 $body ($offset + 6) 0x7c00
    }
    $blocks = @([pscustomobject]@{ Name = 'TTLP'; Data = $body })
    if ($sparse) {
        $pcmp = New-Object byte[] (8 + $banks.Count * 2)
        W16 $pcmp 0 $banks.Count; W16 $pcmp 2 0xbeef; W32 $pcmp 4 8
        for ($b = 0; $b -lt $banks.Count; $b++) { W16 $pcmp (8 + $b * 2) $banks[$b] }
        $blocks += [pscustomobject]@{ Name = 'PMCP'; Data = $pcmp }
    }
    return ,(Make-Nitro 'RLCN' $blocks)
}
function Make-Nscr([int]$entry = 0, [int]$mode = 0, [int]$format = 0, [int]$width = 8, [int]$height = 8) {
    $size = $width * $height / 64 * $(if ($format -eq 1) { 1 } else { 2 })
    $body = New-Object byte[] (12 + $size)
    W16 $body 0 $width; W16 $body 2 $height; W16 $body 4 $mode; W16 $body 6 $format; W32 $body 8 $size
    if ($format -eq 1) { $body[12] = $entry } else { W16 $body 12 $entry }
    return ,(Make-Nitro 'RCSN' @([pscustomobject]@{ Name = 'NRCS'; Data = $body }))
}
function Make-Pac($entries, [bool]$sentinel = $false) {
    $length = 80
    foreach ($entry in $entries) { $length += (80 + $entry.Data.Length + 15) -band -16 }
    $bytes = New-Object byte[] $length
    $offset = 0
    foreach ($entry in $entries) {
        [Text.Encoding]::ASCII.GetBytes($entry.Name).CopyTo($bytes, $offset)
        $step = (80 + $entry.Data.Length + 15) -band -16
        W32 $bytes ($offset + 64) 80; W32 $bytes ($offset + 68) $entry.Data.Length; W32 $bytes ($offset + 72) $step
        $entry.Data.CopyTo($bytes, $offset + 80)
        $offset += $step
    }
    if ($sentinel) {
        W32 $bytes ($offset + 68) ([uint32]::MaxValue)
        W32 $bytes ($offset + 72) ([uint32]::MaxValue)
    }
    return ,$bytes
}
function Save-Fixture([string]$name, [byte[]]$bytes) {
    $path = Join-Path $fixtures $name
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    [IO.File]::WriteAllBytes($path, $bytes)
    return $path
}
function Pixel($bitmap, [int]$x, [int]$y) { return $bitmap.GetPixel($x, $y).ToArgb() }

$spriteBytes = Make-Sprite
$sprite = [DqixGraphics]::ReadSprite($spriteBytes)
$bitmap = [DqixGraphics]::RenderFrame($sprite, 0)
try {
    Assert 'SPR low nibble is left pixel and BGR555 bit15 is ignored' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Red.ToArgb())
    Assert 'SPR high nibble is right pixel' ((Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb())
    Assert 'SPR palette index zero is transparent even when its RGB is white' ($bitmap.GetPixel(2, 0).A -eq 0)
    Assert 'SPR out-of-palette index does not draw' ($bitmap.GetPixel(3, 0).A -eq 0)
} finally { $bitmap.Dispose() }
$spriteBytes16 = Make-Sprite 16
Assert 'SPR 10 00 03 00 header is 16 frames, not LZ10' ([DqixGraphics]::ReadSprite($spriteBytes16).Frames.Count -eq 16)
$sprite8 = New-Object byte[] (20 + 64 + 4 + 512)
[Array]::Copy($spriteBytes, 0, $sprite8, 0, 20)
W16 $sprite8 2 4
$sprite8[20] = 17; $sprite8[21] = 2
W32 $sprite8 84 256; W16 $sprite8 88 0x7fff; W16 $sprite8 122 0x001f; W16 $sprite8 92 0x03e0
$decoded8 = [DqixGraphics]::ReadSprite($sprite8)
$bitmap = [DqixGraphics]::RenderFrame($decoded8, 0)
try {
    Assert 'SPR version 4 uses full byte indices above 15' ($decoded8.Bits -eq 8 -and (Pixel $bitmap 0 0) -eq [Drawing.Color]::Red.ToArgb())
    Assert 'SPR version 4 next byte is next pixel, not upper nibble' ((Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb())
    Assert 'SPR version 4 zero palette index stays transparent' ($bitmap.GetPixel(2, 0).A -eq 0)
    Assert 'SPR version 4 palette starts after full 8bpp payload' ($decoded8.PaletteOffset -eq 84 -and $decoded8.Palette.Length -eq 256)
} finally { $bitmap.Dispose() }
$bad = [byte[]]$spriteBytes.Clone(); W16 $bad 2 5
Reject 'SPR unsupported version still fails explicitly' { [DqixGraphics]::ReadSprite($bad) }
$wideBytes = New-Object byte[] 94
[Array]::Copy($spriteBytes, 0, $wideBytes, 0, 20)
W16 $wideBytes 4 16; W16 $wideBytes 16 1
$wideBytes[28] = 0x21
[Array]::Copy($spriteBytes, 52, $wideBytes, 84, 10)
$bitmap = [DqixGraphics]::RenderFrame([DqixGraphics]::ReadSprite($wideBytes), 0)
try {
    Assert 'SPR wide parts are linear rows, not 8x8 tiles' ((Pixel $bitmap 0 1) -eq [Drawing.Color]::Red.ToArgb() -and $bitmap.GetPixel(0, 2).A -eq 0)
} finally { $bitmap.Dispose() }
$overlap = [DqixGraphics]::ReadSprite($spriteBytes)
$upper = New-Object DqixGraphics+Part
$upper.X = 0; $upper.Y = 0; $upper.Width = 8; $upper.Height = 8
$upper.Pixels = New-Object byte[] 32; $upper.Pixels[0] = 0x0f
$overlap.Frames[0].Parts.Add($upper)
$bitmap = [DqixGraphics]::RenderFrame($overlap, 0)
try {
    Assert 'SPR transparent and out-of-palette overlap retains earlier part' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Red.ToArgb() -and (Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb())
} finally { $bitmap.Dispose() }
$negative = [byte[]]$spriteBytes.Clone(); W16 $negative 12 65535
$bitmap = [DqixGraphics]::RenderFrame([DqixGraphics]::ReadSprite($negative), 0)
try { Assert 'SPR negative part x clips safely with correct source offset' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Lime.ToArgb()) } finally { $bitmap.Dispose() }
$bad = [byte[]]$spriteBytes.Clone(); W16 $bad 16 5
Reject 'SPR excessive exponent is rejected' { [DqixGraphics]::ReadSprite($bad) }
$bad = [byte[]]$spriteBytes.Clone(); W16 $bad 4 0
Reject 'SPR zero image dimensions are rejected' { [DqixGraphics]::ReadSprite($bad) }
Reject 'SPR truncated payload is rejected' { [DqixGraphics]::ReadSprite([byte[]]$spriteBytes[0..30]) }
$bad = [byte[]]$spriteBytes.Clone(); W32 $bad 52 0
Reject 'SPR invalid zero-palette input is not claimed successful' { [DqixGraphics]::ReadSprite($bad) }

$tileBytes = Make-Tiles
$paletteBytes = Make-Palette
$tiles = [DqixGraphics]::ReadTiles($tileBytes)
$palette = [DqixGraphics]::ReadPalette($paletteBytes)
$bitmap = [DqixGraphics]::RenderTiles($tiles, $palette, 0)
try {
    Assert '4bpp tile low nibble is left pixel' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Red.ToArgb())
    Assert '4bpp tile high nibble is right pixel' ((Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb())
    Assert '4bpp tile index zero is transparent' ($bitmap.GetPixel(2, 0).A -eq 0)
    Assert '4bpp last tile pixel uses native row-major nibble' ((Pixel $bitmap 7 7) -eq [Drawing.Color]::Blue.ToArgb())
} finally { $bitmap.Dispose() }
$bitmap = [DqixGraphics]::RenderTiles($tiles, $palette, 1)
try {
    Assert '4bpp raw tile bank variant selects another palette' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Blue.ToArgb())
    Assert '4bpp index zero remains transparent in nonzero bank' ($bitmap.GetPixel(2, 0).A -eq 0)
} finally { $bitmap.Dispose() }
foreach ($case in @(
    @{ Name = 'SCRN horizontal flip'; Entry = 1024; X = 7; Y = 0 },
    @{ Name = 'SCRN vertical flip'; Entry = 2048; X = 0; Y = 7 },
    @{ Name = 'SCRN combined flip'; Entry = 3072; X = 7; Y = 7 }
)) {
    $bitmap = [DqixGraphics]::RenderScreen($tiles, $palette, [DqixGraphics]::ReadScreen((Make-Screen $case.Entry)))
    try { Assert $case.Name ((Pixel $bitmap $case.X $case.Y) -eq [Drawing.Color]::Red.ToArgb()) } finally { $bitmap.Dispose() }
}
$bitmap = [DqixGraphics]::RenderScreen($tiles, $palette, [DqixGraphics]::ReadScreen((Make-Screen 4096)))
try { Assert 'SCRN palette-bank bits are honored' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Blue.ToArgb()) } finally { $bitmap.Dispose() }
$tiles8 = [DqixGraphics]::ReadTiles((Make-Tiles 8))
$bitmap = [DqixGraphics]::RenderScreen($tiles8, $palette, [DqixGraphics]::ReadScreen((Make-Screen 61440)))
try {
    Assert '8bpp uses complete byte index and ignores SCRN bank bits' ((Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb())
    Assert '8bpp zero is transparent' ($bitmap.GetPixel(2, 0).A -eq 0)
} finally { $bitmap.Dispose() }
Reject 'SCRN out-of-bounds tile reference is rejected' { [DqixGraphics]::RenderScreen($tiles, $palette, [DqixGraphics]::ReadScreen((Make-Screen 1))) }
Reject '4bpp unavailable palette bank is rejected' { [DqixGraphics]::RenderTiles($tiles, [ushort[]]$palette[0..15], 1) }
$bad = [byte[]]$tileBytes.Clone(); W32 $bad 12 31
Reject 'CHAR incorrect byte count is rejected' { [DqixGraphics]::ReadTiles($bad) }
$bad = [byte[]]$tileBytes.Clone(); W16 $bad 4 2
Reject 'CHAR inconsistent tile count is rejected' { [DqixGraphics]::ReadTiles($bad) }
$bad = [byte[]]$tileBytes.Clone(); W16 $bad 10 0
Reject 'CHAR unknown bit-depth flag is rejected' { [DqixGraphics]::ReadTiles($bad) }
$bad = Make-Screen; W32 $bad 12 4
Reject 'SCRN incorrect byte count is rejected' { [DqixGraphics]::ReadScreen($bad) }
$bad = [byte[]]$paletteBytes.Clone(); W32 $bad 8 511
Reject 'PALT odd byte count is rejected' { [DqixGraphics]::ReadPalette($bad) }

$ncgrBytes = Make-Ncgr
$nclrBytes = Make-Nclr
$ncgr = [DqixGraphics]::ReadNcgr($ncgrBytes)
$nclr = [DqixGraphics]::ReadNclr($nclrBytes)
Assert 'NCLR PCMP preserves sparse palette IDs rather than renumbering banks' (($nclr.Banks -join ',') -eq '0,3')
$bitmap = [DqixGraphics]::RenderTiles($ncgr, $nclr, 0)
try {
    Assert 'NCGR tiled 4bpp uses low nibble first' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Red.ToArgb() -and (Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb())
    Assert 'Nitro palette index zero is transparent' ($bitmap.GetPixel(2, 0).A -eq 0)
} finally { $bitmap.Dispose() }
$bitmap = [DqixGraphics]::RenderTiles($ncgr, $nclr, 3)
try { Assert 'Sparse NCLR bank variant selects its actual colors' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Blue.ToArgb()) } finally { $bitmap.Dispose() }
Reject 'Missing PCMP bank is not silently filled with black' { [DqixGraphics]::RenderTiles($ncgr, $nclr, 1) }
$linearBytes = Make-Ncgr 4 $true 2 1
$linearBytes[56] = 3
$linearTiles = [DqixGraphics]::ReadNcgr($linearBytes)
$bitmap = [DqixGraphics]::RenderTiles($linearTiles, $nclr, 0)
try {
    Assert 'NCGR linear flag preserves whole-image row pitch instead of tile order' ($linearTiles.Linear -and (Pixel $bitmap 0 1) -eq [Drawing.Color]::Blue.ToArgb() -and $bitmap.GetPixel(8, 0).A -eq 0)
} finally { $bitmap.Dispose() }
$bad = [byte[]]$linearBytes.Clone(); W16 $bad 24 0xffff; W16 $bad 26 0xffff
Reject 'Linear NCGR unknown dimensions are rejected rather than guessed' { [DqixGraphics]::ReadNcgr($bad) }
$tiledUnknown = [byte[]]$ncgrBytes.Clone(); W16 $tiledUnknown 24 0xffff; W16 $tiledUnknown 26 0xffff; W32 $tiledUnknown 32 0x10
Assert 'Tiled NCGR 1D display dimensions are explicitly marked as display-only' ([DqixGraphics]::ReadNcgr($tiledUnknown).DisplayDimensions)
foreach ($case in @(
    @{ Name = 'NSCR horizontal flip'; Entry = 1024; X = 7; Y = 0 },
    @{ Name = 'NSCR vertical flip'; Entry = 2048; X = 0; Y = 7 },
    @{ Name = 'NSCR combined flip and sparse bank'; Entry = 15360; X = 7; Y = 7 }
)) {
    $bitmap = [DqixGraphics]::RenderScreen($ncgr, $nclr, [DqixGraphics]::ReadNscr((Make-Nscr $case.Entry)))
    try {
        $expected = if ($case.Entry -eq 15360) { [Drawing.Color]::Blue.ToArgb() } else { [Drawing.Color]::Red.ToArgb() }
        Assert $case.Name ((Pixel $bitmap $case.X $case.Y) -eq $expected)
    } finally { $bitmap.Dispose() }
}
$wideMap = Make-Nscr 0 0 0 512 256
W16 $wideMap (36 + 1024 * 2) 7
$wideDecoded = [DqixGraphics]::ReadNscr($wideMap)
Assert 'NSCR 512-wide text maps decode 32x32 tile-panel ordering' ($wideDecoded.Entries[32] -eq 7 -and $wideDecoded.Entries[1024] -eq 0)
$eightNcgr = [DqixGraphics]::ReadNcgr((Make-Ncgr 8))
$eightNclr = [DqixGraphics]::ReadNclr((Make-Nclr 8 @(0) $false))
$bitmap = [DqixGraphics]::RenderScreen($eightNcgr, $eightNclr, [DqixGraphics]::ReadNscr((Make-Nscr 61440 1)))
try { Assert 'Nitro 8bpp mode ignores bank bits and uses full bytes' ((Pixel $bitmap 1 0) -eq [Drawing.Color]::Lime.ToArgb()) } finally { $bitmap.Dispose() }
$extendedNclr = [DqixGraphics]::ReadNclr((Make-Nclr 8 @(0, 2) $true $true))
$bitmap = [DqixGraphics]::RenderScreen($eightNcgr, $extendedNclr, [DqixGraphics]::ReadNscr((Make-Nscr 8192 2 2)))
try { Assert 'Extended 8bpp NCLR banks and affine-extended screen mode are retained' ((Pixel $bitmap 0 0) -eq [Drawing.Color]::Blue.ToArgb()) } finally { $bitmap.Dispose() }
Assert 'Affine NSCR uses byte tile entries' ([DqixGraphics]::ReadNscr((Make-Nscr 37 1 1)).Entries[0] -eq 37)
$bad = [byte[]]$ncgrBytes.Clone(); W32 $bad 44 0xffffff
Reject 'NCGR data offsets are bounds checked' { [DqixGraphics]::ReadNcgr($bad) }
$bad = [byte[]]$ncgrBytes.Clone(); W32 $bad 36 2
Reject 'Unknown NCGR linear/tiled format is not guessed' { [DqixGraphics]::ReadNcgr($bad) }
$bad = [byte[]]$ncgrBytes.Clone(); W32 $bad 28 5
Reject 'Unsupported NCGR pixel depth is rejected' { [DqixGraphics]::ReadNcgr($bad) }
$bad = [byte[]]$nclrBytes.Clone(); W16 $bad ($bad.Length - 2) 0
Reject 'NCLR duplicate PCMP bank IDs are rejected' { [DqixGraphics]::ReadNclr($bad) }
$bad = Make-Nscr; W16 $bad 30 3
Reject 'Unknown NSCR map format is rejected' { [DqixGraphics]::ReadNscr($bad) }
$bad = [byte[]]$ncgrBytes.Clone(); W16 $bad 4 0xfffe
Reject 'Big-endian Nitro header is rejected rather than misread' { [DqixGraphics]::ReadNcgr($bad) }

$simpleEntries = @([pscustomobject]@{ Name = 'frame.spr'; Data = $spriteBytes })
$pac = Make-Pac $simpleEntries
Assert 'PAC valid payload bytes are preserved' ([DqixGraphics]::ReadPac($pac)[0].Data.Length -eq $spriteBytes.Length)
Assert 'PAC ffffffff size-and-step terminator is supported' ([DqixGraphics]::ReadPac((Make-Pac $simpleEntries $true)).Count -eq 1)
foreach ($name in @('..\escape.spr', 'sub\..\escape.spr', 'C:\escape.spr', '\\server\share.spr', 'CON.spr', 'trailing.\x.spr', 'x:spr')) {
    Reject "PAC rejects unsafe member $name" { [DqixGraphics]::SafeMemberName($name) }
}
$bad = [byte[]]$pac.Clone(); W32 $bad 72 81
Reject 'PAC malformed next-entry distance is rejected' { [DqixGraphics]::ReadPac($bad) }
Reject 'PAC missing end marker is rejected' { [DqixGraphics]::ReadPac([byte[]]$pac[0..($pac.Length - 81)]) }

$nested = Make-Pac @([pscustomobject]@{ Name = 'all.spr'; Data = $spriteBytes16 })
$duplicate = Make-Pac @(
    [pscustomobject]@{ Name = 'same.spr'; Data = $spriteBytes },
    [pscustomobject]@{ Name = 'same.spr'; Data = $spriteBytes }
)
Save-Fixture 'nested.pac' (Make-Pac @([pscustomobject]@{ Name = 'nested.pac'; Data = $nested })) | Out-Null
Save-Fixture 'duplicate.pac' $duplicate | Out-Null
Save-Fixture 'raw\art.bncg' $tileBytes | Out-Null
Save-Fixture 'raw\art.bncl' $paletteBytes | Out-Null
Save-Fixture 'screen\art.bncg' $tileBytes | Out-Null
Save-Fixture 'screen\art.bncl' $paletteBytes | Out-Null
Save-Fixture 'screen\art.bnsc' (Make-Screen) | Out-Null
Save-Fixture 'ambiguous\one.bncg' $tileBytes | Out-Null
Save-Fixture 'ambiguous\two.bncg' $tileBytes | Out-Null
Save-Fixture 'ambiguous\art.bncl' $paletteBytes | Out-Null
Save-Fixture 'ambiguous\other.bnsc' (Make-Screen) | Out-Null
Save-Fixture 'bad.spr' ([byte[]](0, 0, 3, 0)) | Out-Null
Save-Fixture 'layout.lia' ([byte[]](1, 2, 3)) | Out-Null
Save-Fixture 'tdata_en.pac' ([byte[]](1, 2, 3)) | Out-Null
$syntheticOutput = Join-Path $run 'synthetic'
$synthetic = & (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -InputDirectory $fixtures -OutputDirectory $syntheticOutput
Assert 'Synthetic pass explicitly remains incomplete' (-not $synthetic.Complete)
Assert 'All nested SPR frames and duplicate-named SPR members are exported' ($synthetic.StaticFrames -eq 18)
Assert 'Every raw 4bpp palette bank is retained even with screen mappings' ($synthetic.TileSheets -eq 64)
Assert 'Ambiguous tilesets do not silently produce a screen PNG' ($synthetic.ScreenLayers -eq 1)
Assert 'Invalid sprite produces an explicit failure' ($synthetic.Failed -eq 1)
$syntheticFiles = @(Import-Csv -LiteralPath (Join-Path $syntheticOutput 'files.csv'))
$dupes = @($syntheticFiles | Where-Object { $_.Member -eq 'same.spr' })
Assert 'Duplicate PAC filenames preserve two distinct files' ($dupes.Count -eq 2 -and $dupes[0].Path -ne $dupes[1].Path)
$issueRows = @(Import-Csv -LiteralPath (Join-Path $syntheticOutput 'unresolved.csv'))
Assert 'Ambiguous pair candidates appear explicitly in unresolved report' (@($issueRows | Where-Object Detail -match 'ambiguous tileset.*one.bncg.*two.bncg').Count -eq 1)
Assert 'LIA positioning and tdata PAC are explicitly unresolved' (@($issueRows | Where-Object { $_.Kind -eq 'LIA' -or $_.Detail -match 'tdata language PAC' }).Count -eq 2)
Reject 'Exporter refuses an existing output directory' { & (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -InputDirectory $fixtures -OutputDirectory $syntheticOutput }
Reject 'Exporter refuses output inside input directory' { & (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -InputDirectory $fixtures -OutputDirectory (Join-Path $fixtures 'output') }

$statusRows = New-Object 'System.Collections.Generic.List[object]'
$skipStatuses = @('archive-extracted', 'duplicate-archive', 'nitro-input')
for ($i = 0; $i -lt 500; $i++) {
    $statusRows.Add([pscustomobject]@{
        Path = "missing_non2d_$i.bin"; Source = "upstream/non2d/$i"; Id = "skip-$i"
        Status = $skipStatuses[$i % 3]; Signature = 'BMD0'
    })
}
$statusSprite = Save-Fixture 'status.spr' $spriteBytes
foreach ($status in @('archive-extracted', 'duplicate-archive', 'nitro-input', 'unresolved', 'failed')) {
    $statusRows.Add([pscustomobject]@{
        Path = 'status.spr'; Source = "status/$status.spr"; Id = "status-$status"; Status = $status; Signature = ''
    })
}
$signatureTiles = Save-Fixture 'status_signature\art.bin' $tileBytes
$signaturePalette = Save-Fixture 'status_signature\art.bncl' $paletteBytes
$statusRows.Add([pscustomobject]@{ Path = $signatureTiles; Source = 'signature/art.bin'; Id = 'signature-tiles'; Status = 'nitro-input'; Signature = 'CHAR' })
$statusRows.Add([pscustomobject]@{ Path = $signaturePalette; Source = 'signature/art.bncl'; Id = 'signature-palette'; Status = 'archive-extracted'; Signature = 'PALT' })
$genericTiles = Save-Fixture 'status_generic\art.bin' $tileBytes
$genericPalette = Save-Fixture 'status_generic\art.bncl' $paletteBytes
$statusRows.Add([pscustomobject]@{ Path = $genericTiles; Source = 'generic/art.bin'; Id = 'generic-tiles'; Status = 'failed'; Signature = '' })
$statusRows.Add([pscustomobject]@{ Path = $genericPalette; Source = 'generic/art.bncl'; Id = 'generic-palette'; Status = 'unresolved'; Signature = '' })
$statusRows.Add([pscustomobject]@{ Path = 'nested.pac'; Source = 'generic/nested.pac'; Id = 'generic-pac'; Status = 'failed'; Signature = '' })
$statusManifest = Join-Path $fixtures 'statuses.csv'
$statusRows | Export-Csv -LiteralPath $statusManifest -NoTypeInformation -Encoding UTF8
$statusOutput = Join-Path $run 'statuses'
$statusMessages = @(& (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -ManifestPath $statusManifest -OutputDirectory $statusOutput 6>&1)
$statusSummary = @($statusMessages | Where-Object { $_ -isnot [Management.Automation.InformationRecord] })[0]
Assert '500 known non2D upstream statuses skip missing paths without opening payloads' ($statusSummary.SkippedUpstream -eq 500 -and $statusSummary.Failed -eq 0)
Assert 'Supported SPR files override every upstream skip status' ($statusSummary.StaticFrames -eq 21)
Assert 'Custom magic overrides nitro status and generic failed data is probed' ($statusSummary.TileSheets -eq 32)
Assert 'Progress prints after 500 inputs are inventoried' (@($statusMessages | Where-Object { $_.ToString() -like '*inventoried 500/*' }).Count -eq 1)
Assert 'Progress prints after 500 files are processed' (@($statusMessages | Where-Object { $_.ToString() -like '*processed 500 files*' }).Count -eq 1)
$statusInventory = @(Import-Csv -LiteralPath (Join-Path $statusOutput 'files.csv'))
Assert 'Skipped upstream rows retain status, identity, source and explicit no-read reason' (@($statusInventory | Where-Object {
    $_.Status -eq 'skipped-upstream' -and $_.OriginalId -like 'skip-*' -and $_.Source -like 'upstream/non2d/*' -and $_.Detail -like 'No payload read:*'
}).Count -eq 500)
$statusUnresolved = @(Import-Csv -LiteralPath (Join-Path $statusOutput 'unresolved.csv'))
Assert 'Skipped upstream rows remain in explicit unresolved inventory' (@($statusUnresolved | Where-Object Status -eq 'skipped-upstream').Count -eq 500)

$nitroRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($item in @(
    @{ Name = 'nitro\art.NCGR'; Data = $ncgrBytes; Signature = 'RGCN' },
    @{ Name = 'nitro\art.NCLR'; Data = $nclrBytes; Signature = 'RLCN' },
    @{ Name = 'nitro\art.NSCR'; Data = (Make-Nscr 15360); Signature = 'RCSN' },
    @{ Name = 'nitro_ambiguous\art.NCGR'; Data = $ncgrBytes; Signature = 'RGCN' },
    @{ Name = 'nitro_ambiguous\one.NCLR'; Data = $nclrBytes; Signature = 'RLCN' },
    @{ Name = 'nitro_ambiguous\two.NCLR'; Data = $nclrBytes; Signature = 'RLCN' }
)) {
    $path = Save-Fixture $item.Name $item.Data
    $nitroRows.Add([pscustomobject]@{ Path = $path; Source = $item.Name; Id = $item.Name; Status = 'nitro-input'; Signature = $item.Signature })
}
$nitroOriginalPaths = @(
    'UNPACKED\data\data\ani\obj_minimap.NCGR',
    'UNPACKED\data\data\ani\obj_minimap.NCLR',
    'UNPACKED\data\data\ani\obj_minimap.NCER',
    'UNPACKED\data\dwc\utility.bin'
)
$nitroOriginalHashes = @{}
foreach ($name in $nitroOriginalPaths) {
    $path = Join-Path $PSScriptRoot $name
    $nitroOriginalHashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $nitroRows.Add([pscustomobject]@{ Path = $path; Source = $name; Id = $name; Status = 'unresolved'; Signature = '' })
}
$nitroManifest = Join-Path $fixtures 'nitro.csv'
$nitroRows | Export-Csv -LiteralPath $nitroManifest -NoTypeInformation -Encoding UTF8
$nitroOutput = Join-Path $run 'nitro'
$nitroSummary = & (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -ManifestPath $nitroManifest -OutputDirectory $nitroOutput
Assert 'Nitro sample pass has no decode/render failures' ($nitroSummary.Failed -eq 0)
Assert 'Minimap eight palette banks plus synthetic two sparse banks are all exported' ($nitroSummary.TileSheets -eq 10)
Assert 'Nitro screen map exports separately from raw character sheets' ($nitroSummary.ScreenLayers -eq 1)
$nitroImages = @(Import-Csv -LiteralPath (Join-Path $nitroOutput 'images.csv'))
$nitroIssues = @(Import-Csv -LiteralPath (Join-Path $nitroOutput 'unresolved.csv'))
Assert 'Nitro palette ambiguity remains explicit instead of guessing' (@($nitroIssues | Where-Object Detail -match 'ambiguous palette.*one.NCLR.*two.NCLR').Count -eq 1)
Assert 'NCER composition and DWC utility container remain explicitly unresolved' (@($nitroIssues | Where-Object { $_.Source -like '*obj_minimap.NCER' -or $_.Source -like '*dwc\utility.bin' }).Count -eq 2)
Assert 'Sparse Nitro bank IDs survive PNG provenance' ((@($nitroImages | Where-Object Source -eq 'nitro\art.NCGR' | Select-Object -ExpandProperty PaletteBank) -join ',') -eq '0,3')
$minimap = [DqixGraphics]::ReadNcgr([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $nitroOriginalPaths[0])))
$minimapPalette = [DqixGraphics]::ReadNclr([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $nitroOriginalPaths[1])))
Assert 'Original minimap has 209 4bpp tiles and eight actual PCMP banks' ($minimap.Count -eq 209 -and $minimap.Bits -eq 4 -and $minimapPalette.Banks.Count -eq 8 -and $minimap.DisplayDimensions)
$bitmap = [DqixGraphics]::RenderTiles($minimap, $minimapPalette, 0)
try {
    Assert 'Original minimap first pixel follows palette index 14 and last padding stays transparent' ((Pixel $bitmap 0 0) -eq [DqixGraphics]::Color555($minimapPalette.Colors[0][14]) -and $bitmap.GetPixel(255, 55).A -eq 0)
} finally { $bitmap.Dispose() }
foreach ($path in $nitroOriginalHashes.Keys) {
    Assert "Nitro/DWC original unchanged: $([IO.Path]::GetFileName($path))" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $nitroOriginalHashes[$path])
}

$suffixRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($item in @(
    @{ Name = 'suffix\unused.spr.svn-base'; Data = $spriteBytes },
    @{ Name = 'suffix\unused.pac.svn-base'; Data = (Make-Pac @([pscustomobject]@{ Name = 'nested.spr.svn-base'; Data = $spriteBytes })) },
    @{ Name = 'suffix\art.NCGR.SVN-BASE'; Data = $ncgrBytes },
    @{ Name = 'suffix\art.NCLR'; Data = $nclrBytes },
    @{ Name = 'suffix\other.NCLR.svn-base'; Data = $nclrBytes },
    @{ Name = 'suffix\unknown.dat.svn-base'; Data = $spriteBytes },
    @{ Name = 'suffix\invalid.spr.svn-base'; Data = [byte[]](1, 0, 99, 0) },
    @{ Name = 'suffix\.svn\prop-base\bt_combo_12.spr.svn-base'; Data = [Text.Encoding]::ASCII.GetBytes("K 13`nsvn:mime-type`n") },
    @{ Name = 'suffix\renamed.spr.svn-base'; Source = 'archive.gp2::.svn\prop-base\renamed.spr.svn-base'; Data = [Text.Encoding]::ASCII.GetBytes('K 13') },
    @{ Name = 'suffix\.svn\text-base\development.spr.svn-base'; Data = $spriteBytes }
)) {
    $path = Save-Fixture $item.Name $item.Data
    $source = if ($item.ContainsKey('Source')) { $item.Source } else { $item.Name }
    $suffixRows.Add([pscustomobject]@{ Path = $path; Source = $source; Id = $item.Name; Status = 'unresolved' })
}
$suffixManifest = Join-Path $fixtures 'suffixes.csv'
$suffixRows | Export-Csv -LiteralPath $suffixManifest -NoTypeInformation -Encoding UTF8
$suffixOutput = Join-Path $run 'suffixes'
$suffixSummary = & (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -ManifestPath $suffixManifest -OutputDirectory $suffixOutput
Assert 'SVN-base SPR and recursive PAC members export every recognized static frame' ($suffixSummary.StaticFrames -eq 3)
Assert 'SVN-base basename pairing chooses exact Nitro palette despite another candidate' ($suffixSummary.TileSheets -eq 2)
Assert 'SVN-base SPR selection still validates the sprite header' ($suffixSummary.Failed -eq 1)
$suffixFiles = @(Import-Csv -LiteralPath (Join-Path $suffixOutput 'files.csv'))
$suffixImages = @(Import-Csv -LiteralPath (Join-Path $suffixOutput 'images.csv'))
Assert 'Unknown SVN-base binary is not guessed as a SPR from its valid-looking header' (@($suffixFiles | Where-Object { $_.Member -eq 'unknown.dat.svn-base' -and $_.Status -eq 'unresolved' }).Count -eq 1)
Assert 'SVN-base input and nested-member source provenance remain unmodified' (@($suffixImages | Where-Object {
    $_.Kind -eq 'sprite-frame' -and ($_.Source -eq 'suffix\unused.spr.svn-base' -or $_.Source -eq 'suffix\unused.pac.svn-base::nested.spr.svn-base')
}).Count -eq 2)
Assert 'Case-insensitive SVN-base format selection preserves actual filenames' (@($suffixFiles | Where-Object {
    $_.Member -eq 'art.NCGR.SVN-BASE' -and $_.Kind -eq 'NCGR' -and $_.Path.EndsWith('art.NCGR.SVN-BASE')
}).Count -eq 1)
Assert 'SVN prop-base metadata is skipped without a failed SPR decode' ($suffixSummary.SkippedMetadata -eq 2 -and $suffixSummary.Failed -eq 1)
Assert 'SVN metadata detection honors archived Source paths even when disk names differ' (@($suffixFiles | Where-Object {
    $_.Source -eq 'archive.gp2::.svn\prop-base\renamed.spr.svn-base' -and $_.Kind -eq 'SVN-metadata' -and $_.Status -eq 'skipped-metadata'
}).Count -eq 1)
Assert 'SVN text-base development copy remains eligible and produces a PNG' (@($suffixImages | Where-Object Source -eq 'suffix\.svn\text-base\development.spr.svn-base').Count -eq 1)

# C# stage parity: the ported stage must write the same file list, sizes and hashes as the
# script did on the same prepared workspace, and it must refuse to write over its own output.
# The comparison needs the desktop build and a prepared build; when either is missing the run
# says so instead of passing quietly.
$appDll = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_2D') -Directory -ErrorAction SilentlyContinue |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.Parent.FullName 'TEXTURE_EXPORT\files.csv') -PathType Leaf } | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnet -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: 2d C# parity needs the desktop build and a prepared workspace that holds TEXTURE_2D.'
}
else {
    function Map-Tree([string]$root) {
        $map = @{}
        foreach ($file in Get-ChildItem -LiteralPath $root -File -Recurse) {
            $map[$file.FullName.Substring($root.Length).TrimStart('\')] = $file
        }
        return $map
    }
    $build = $preparedBuilds[0].Parent.FullName
    $manifestPath = Join-Path (Join-Path $build 'TEXTURE_EXPORT') 'files.csv'
    $csharpOutput = Join-Path $run 'csharp-2d'
    & $dotnet $appDll '-Stage2d' $manifestPath '-Out' $csharpOutput | Out-Null
    Assert 'The C# 2d stage exits cleanly on the prepared workspace' ($LASTEXITCODE -eq 0)
    $scriptTree = Map-Tree (Join-Path $build 'TEXTURE_2D')
    $csharpTree = Map-Tree $csharpOutput
    $onlyScript = @($scriptTree.Keys | Where-Object { -not $csharpTree.ContainsKey($_) })
    $onlyCsharp = @($csharpTree.Keys | Where-Object { -not $scriptTree.ContainsKey($_) })
    Assert ("C# 2d writes the same {0}-file list as the script (0 missing, 0 extra)" -f $scriptTree.Count) ($onlyScript.Count -eq 0 -and $onlyCsharp.Count -eq 0 -and $csharpTree.Count -eq $scriptTree.Count)
    # The five report files name the folder they describe, so they are compared as text with that
    # folder replaced, and the PNG and PAC outputs are compared as bytes.
    $reports = @('files.csv', 'images.csv', 'unresolved.csv', 'failed.csv', 'summary.json')
    $sizeMismatch = @($scriptTree.Keys | Where-Object { $reports -notcontains $_ -and $scriptTree[$_].Length -ne $csharpTree[$_].Length })
    Assert 'C# 2d writes the same size for every PNG and PAC file' ($sizeMismatch.Count -eq 0)
    $hashMismatch = New-Object 'System.Collections.Generic.List[string]'
    foreach ($key in $scriptTree.Keys) {
        if ($reports -contains $key) { continue }
        if ((Get-FileHash -LiteralPath $scriptTree[$key].FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $csharpTree[$key].FullName -Algorithm SHA256).Hash) { $hashMismatch.Add($key) }
    }
    Assert 'C# 2d writes the same SHA256 for every PNG and PAC file' ($hashMismatch.Count -eq 0)
    $scriptJson = Get-Content -LiteralPath (Join-Path (Join-Path $build 'TEXTURE_2D') 'summary.json') -Raw | ConvertFrom-Json
    $csharpJson = Get-Content -LiteralPath (Join-Path $csharpOutput 'summary.json') -Raw | ConvertFrom-Json
    # Reports name paths relative to the build folder; mask each run's output folder (relative today,
    # absolute from an older prepared workspace) before comparing the report text.
    function Read-Normalized([string]$path, [string]$output) {
        $text = Get-Content -LiteralPath $path -Raw
        return $text.Replace($output.Replace('\', '\\'), 'ROOT').Replace($output, 'ROOT').Replace($output.Replace('\', '/'), 'ROOT')
    }
    foreach ($report in $reports) {
        $left = Read-Normalized (Join-Path (Join-Path $build 'TEXTURE_2D') $report) ([string]$scriptJson.OutputDirectory)
        $right = Read-Normalized (Join-Path $csharpOutput $report) ([string]$csharpJson.OutputDirectory)
        Assert "C# 2d writes the same $report as the script" ($left -ceq $right)
    }
    # summary.json must name the declared output folder relative to the build, not a temporary one.
    $expectedRelative = $csharpOutput.Substring($PSScriptRoot.TrimEnd('\').Length + 1)
    Assert 'C# 2d summary names the declared output folder relative to the build' ($csharpJson.OutputDirectory -eq $expectedRelative -and
        (Split-Path -Leaf $csharpJson.OutputDirectory) -eq 'csharp-2d' -and $csharpJson.OutputDirectory -notmatch '^[A-Za-z]:')
    # The second run must fail with the stage's own refusal, so its error output is expected here.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $dotnet $appDll '-Stage2d' $manifestPath '-Out' $csharpOutput *> $null
    $guardExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'The C# 2d stage refuses to write over an existing output directory' ($guardExit -ne 0)
    Assert 'A refused 2d run leaves the existing output files untouched' ((Map-Tree $csharpOutput).Count -eq $scriptTree.Count)
}

$originalNames = @(
    'UNPACKED\data\data\ani\arrow0.spr',
    'UNPACKED\data\data\ani\al_qu.spr',
    'UNPACKED\data\data\ani\bg_btl3.pac',
    'EXPORT_TEST\gp2\export\bgds_en.pac',
    'UNPACKED\data\data\ani\n001a_test.spr',
    'UNPACKED\data\data\ani\waku.spr',
    'UNPACKED\data\data\menu\dqa_rox.spr'
)
$originals = @()
$before = @{}
$i = 0
foreach ($name in $originalNames) {
    $path = Join-Path $PSScriptRoot $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf) -and $name -like '*bgds_en.pac') {
        # The repository carries no extracted game assets, so when the old EXPORT_TEST copy is
        # absent this sample comes from the prepared workspace that really produces it.
        $workspaceSamples = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_EXPORT\assets\*\export\bgds_en.pac') -File -ErrorAction SilentlyContinue | Sort-Object FullName)
        if ($workspaceSamples.Count -gt 0) { $path = $workspaceSamples[0].FullName }
    }
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required original sample not found: $path" }
    $before[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $originals += [pscustomobject]@{ Path = $path; Source = $name; Id = "sample-$i"; Status = 'unresolved' }
    $i++
}
$manifest = Join-Path $fixtures 'samples.csv'
$originals | Export-Csv -LiteralPath $manifest -NoTypeInformation -Encoding UTF8
$sampleOutput = Join-Path $run 'originals'
$samples = & (Join-Path $PSScriptRoot 'Export-Dqix2D.ps1') -ManifestPath $manifest -OutputDirectory $sampleOutput
Assert 'Original samples have no parse/render failures' ($samples.Failed -eq 0)
Assert 'All original sample SPR frames including local exceptions are exported' ($samples.StaticFrames -eq 7)
Assert 'Original samples preserve all three tilesets times 16 palette banks' ($samples.TileSheets -eq 48)
Assert 'Only unambiguous original screen layers are exported' ($samples.ScreenLayers -eq 15)
$sampleImages = @(Import-Csv -LiteralPath (Join-Path $sampleOutput 'images.csv'))
$arrow = @($sampleImages | Where-Object { $_.Source -like '*arrow0.spr' })[0]
$alqu = @($sampleImages | Where-Object { $_.Source -like '*al_qu.spr' })[0]
Assert 'arrow0 sample has documented 16x16 dimensions' ($arrow.Width -eq '16' -and $arrow.Height -eq '16')
Assert 'al_qu sample has documented 24x24 dimensions' ($alqu.Width -eq '24' -and $alqu.Height -eq '24')
Assert 'Manifest OriginalId and Source provenance survive nested PAC extraction' (@($sampleImages | Where-Object { $_.Source -like '*bgds_en.pac::*' -and $_.OriginalId -eq 'sample-3' }).Count -eq 30)
$sampleIssues = @(Import-Csv -LiteralPath (Join-Path $sampleOutput 'unresolved.csv'))
Assert 'bg_btl3 multiple CHAR ambiguity is not guessed by largest size' (@($sampleIssues | Where-Object Detail -match 'ambiguous tileset').Count -eq 9)
$n001 = [DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'UNPACKED\data\data\ani\n001a_test.spr')))
$dqa = [DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'UNPACKED\data\data\menu\dqa_rox.spr')))
$waku = [DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'UNPACKED\data\data\ani\waku.spr')))
Assert 'n001a_test version 4 walks three frames to a 256-color palette at 15460' ($n001.Version -eq 4 -and $n001.Frames.Count -eq 3 -and $n001.PaletteOffset -eq 15460 -and $n001.Palette.Length -eq 256 -and $n001.TrailingBytes -eq 206)
Assert 'dqa_rox version 4 walks four parts to a 256-color palette at 18476' ($dqa.Version -eq 4 -and $dqa.Frames[0].Parts.Count -eq 4 -and $dqa.PaletteOffset -eq 18476 -and $dqa.Palette.Length -eq 256 -and $dqa.TrailingBytes -eq 126)
Assert 'waku exponent-4 parts walk to 16-color palette at 12316' ($waku.Bits -eq 4 -and $waku.Frames[0].Parts[0].Width -eq 128 -and $waku.PaletteOffset -eq 12316 -and $waku.TrailingBytes -eq 126)
foreach ($path in $before.Keys) {
    Assert "Original source unchanged: $([IO.Path]::GetFileName($path))" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $before[$path])
}
Assert 'Explicit empty failed CSV still has headers' ((Get-Content -LiteralPath (Join-Path $sampleOutput 'failed.csv') -TotalCount 1) -match '"Detail"')
$spriteAudit = $null
if ($AllOriginalSprites) {
    $auditRows = New-Object 'System.Collections.Generic.List[object]'
    $originalSprites = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'UNPACKED\data') -Filter '*.spr' -File -Recurse | Sort-Object FullName)
    foreach ($file in $originalSprites) {
        try {
            $decoded = [DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes($file.FullName))
            $auditRows.Add([pscustomobject]@{
                Path = $file.FullName; Bytes = $file.Length; Status = 'parsed'
                Version = $decoded.Version; Bits = $decoded.Bits; Frames = $decoded.Frames.Count
                PaletteOffset = $decoded.PaletteOffset; Colors = $decoded.Palette.Length; TrailingBytes = $decoded.TrailingBytes; Error = ''
            })
        }
        catch {
            $auditRows.Add([pscustomobject]@{
                Path = $file.FullName; Bytes = $file.Length; Status = 'failed'
                Version = ''; Bits = ''; Frames = 0; PaletteOffset = ''; Colors = ''; TrailingBytes = ''; Error = $_.Exception.Message
            })
        }
        if ($auditRows.Count % 500 -eq 0) { Write-Host ("SPR parser audit: {0}/{1}" -f $auditRows.Count, $originalSprites.Count) }
    }
    $auditRows | Export-Csv -LiteralPath (Join-Path $run 'all-original-sprites.csv') -NoTypeInformation -Encoding UTF8
    $spriteAudit = [pscustomobject]@{
        Total = $originalSprites.Count; Passed = @($auditRows | Where-Object Status -eq 'parsed').Count
        Failed = @($auditRows | Where-Object Status -eq 'failed').Count
        Frames = ($auditRows | Measure-Object -Property Frames -Sum).Sum
        Version4Files = @($auditRows | Where-Object Version -eq 4).Count
        PngsWrittenByAudit = 0
    }
    Assert 'All original SPR files parse without writing audit PNGs' ($spriteAudit.Total -gt 0 -and $spriteAudit.Failed -eq 0)
}
$results | Export-Csv -LiteralPath (Join-Path $run 'assertions.csv') -NoTypeInformation -Encoding UTF8
$report = [pscustomobject]@{ Passed = $results.Count; Failed = 0; Synthetic = $synthetic; StatusManifest = $statusSummary; NitroSamples = $nitroSummary; SuffixSamples = $suffixSummary; OriginalSamples = $samples; AllOriginalSprites = $spriteAudit; OutputDirectory = $run }
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'test-summary.json') -Encoding UTF8
Remove-Item -LiteralPath $fixtures -Recurse -Force
$report
