# Agent 2 synthetic fixture builders for consolidated-conversion tests (no ROM).
Set-StrictMode -Version Latest

function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) { foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) } }
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Align4([int]$v) { return (($v + 3) -band -4) }

function New-Pixels4([int[]]$nibbles) {
    $b = New-Object byte[] 32
    for ($i = 0; $i -lt $nibbles.Length -and $i -lt 64; $i++) {
        $v = [int]$nibbles[$i] -band 15
        if (($i % 2) -eq 0) { $b[[int]($i / 2)] = $b[[int]($i / 2)] -bor [byte]$v }
        else { $b[[int](($i - 1) / 2)] = $b[[int](($i - 1) / 2)] -bor [byte]($v -shl 4) }
    }
    return ,$b
}

function New-PaletteWords([int]$colorCount) {
    $words = New-Object 'int[]' $colorCount
    for ($i = 0; $i -lt $colorCount; $i++) {
        $arch = $i % 32
        $c = if ($arch -eq 0) { 0x0000 } elseif ($arch -eq 1) { 0x001F } elseif ($arch -eq 2) { 0x03E0 } else { 0x7C00 }
        if ($i -ge 16 -and $i -lt 32) { $c = 0x7FFF - $c }
        # Mix the low bits so 15-bit words and expanded 8-bit channels differ between colors.
        $c = ($c -bxor (($i * 37 + 11) -band 0x7FFF)) -band 0x7FFF
        $words[$i] = $c
    }
    return ,$words
}

function New-Palette([int]$colorCount) {
    $l = New-List
    Add-Ascii $l 'PALT'
    Add-U32 $l 0
    Add-U32 $l ($colorCount * 2)
    foreach ($c in (New-PaletteWords $colorCount)) { Add-U16 $l $c }
    return ,([byte[]]$l.ToArray())
}

function New-Bncg([int]$tiles, [int]$width, [int]$height, [bool]$drawPixels) {
    $l = New-List
    Add-Ascii $l 'CHAR'
    Add-U16 $l $tiles; Add-U16 $l $width; Add-U16 $l $height
    Add-U16 $l 0x7C00
    Add-U32 $l ($tiles * 32)
    for ($t = 0; $t -lt $tiles; $t++) {
        $p = New-Pixels4 @(($t + 1), 2, 3, 4)
        if (-not $drawPixels) { $p = New-Pixels4 @(0) }
        Add-Bytes $l $p
    }
    return ,([byte[]]$l.ToArray())
}

function New-Screen([int]$width, [int]$height, [int[]]$entries) {
    $l = New-List
    Add-Ascii $l 'SCRN'
    Add-U16 $l $width; Add-U16 $l $height
    Add-U32 $l 0
    Add-U32 $l ($entries.Length * 2)
    foreach ($e in $entries) { Add-U16 $l $e }
    return ,([byte[]]$l.ToArray())
}

function New-NcgrTiles([int]$tileCount, [int]$width, [int]$height, [int]$format, [int]$mapping, [int]$seed) {
    $bits = if ($format -eq 3) { 4 } else { 8 }
    $tileBytes = if ($bits -eq 4) { 32 } else { 64 }
    $pixels = New-Object byte[] ($tileCount * $tileBytes)
    for ($i = 0; $i -lt $pixels.Length; $i++) { $pixels[$i] = [byte]((($i * 7 + $seed * 13 + 1) -band 0xFF)) }
    $rahc = New-List
    Add-U16 $rahc $height; Add-U16 $rahc $width
    Add-U32 $rahc $format
    Add-U32 $rahc $mapping
    Add-U32 $rahc 0
    Add-U32 $rahc $pixels.Length
    Add-U32 $rahc 24
    Add-Bytes $rahc $pixels
    $block = New-List
    Add-Ascii $block 'RAHC'
    Add-U32 $block (8 + $rahc.Count)
    Add-Bytes $block $rahc.ToArray()
    $all = New-List
    Add-Ascii $all 'RGCN'
    Add-U16 $all 0xFEFF; Add-U16 $all 0x100
    Add-U32 $all (16 + $block.Count)
    Add-U16 $all 16; Add-U16 $all 1
    Add-Bytes $all $block.ToArray()
    return ,([byte[]]$all.ToArray())
}

function New-Nclr([int]$banks, [int]$format) {
    $colorsPerBank = if ($format -eq 3) { 16 } else { 256 }
    $ttlpBody = New-List
    Add-U32 $ttlpBody $format
    Add-U32 $ttlpBody 0
    Add-U32 $ttlpBody ($banks * $colorsPerBank * 2)
    Add-U32 $ttlpBody 16
    foreach ($c in (New-PaletteWords ($banks * $colorsPerBank))) { Add-U16 $ttlpBody $c }
    $block = New-List
    Add-Ascii $block 'TTLP'
    Add-U32 $block (8 + $ttlpBody.Count)
    Add-Bytes $block $ttlpBody.ToArray()
    $all = New-List
    Add-Ascii $all 'RLCN'
    Add-U16 $all 0xFEFF; Add-U16 $all 0x100
    Add-U32 $all (16 + $block.Count)
    Add-U16 $all 16; Add-U16 $all 1
    Add-Bytes $all $block.ToArray()
    return ,([byte[]]$all.ToArray())
}

function New-NclrPcmp([int[]]$bankIds, [int]$format) {
    $colorsPerBank = if ($format -eq 3) { 16 } else { 256 }
    $count = $bankIds.Length
    $ttlpBody = New-List
    Add-U32 $ttlpBody $format
    Add-U32 $ttlpBody 0
    Add-U32 $ttlpBody ($count * $colorsPerBank * 2)
    Add-U32 $ttlpBody 16
    foreach ($c in (New-PaletteWords ($count * $colorsPerBank))) { Add-U16 $ttlpBody $c }
    $pcmpBody = New-List
    Add-U16 $pcmpBody $count
    Add-U16 $pcmpBody 0
    Add-U32 $pcmpBody 8
    foreach ($id in $bankIds) { Add-U16 $pcmpBody $id }
    while (($pcmpBody.Count % 4) -ne 0) { $pcmpBody.Add([byte]0) }
    $blocks = New-List
    Add-Ascii $blocks 'TTLP'; Add-U32 $blocks (8 + $ttlpBody.Count); Add-Bytes $blocks $ttlpBody.ToArray()
    Add-Ascii $blocks 'PMCP'; Add-U32 $blocks (8 + $pcmpBody.Count); Add-Bytes $blocks $pcmpBody.ToArray()
    $all = New-List
    Add-Ascii $all 'RLCN'
    Add-U16 $all 0xFEFF; Add-U16 $all 0x100
    Add-U32 $all (16 + $blocks.Count)
    Add-U16 $all 16; Add-U16 $all 2
    Add-Bytes $all $blocks.ToArray()
    return ,([byte[]]$all.ToArray())
}

function New-Ncer([int]$tileIndex, [int]$bank, [int]$size, [int]$shape) {
    $cebk = New-List
    Add-U16 $cebk 1; Add-U16 $cebk 0; Add-U32 $cebk 24
    Add-U32 $cebk 0; Add-U32 $cebk 0; Add-U32 $cebk 0; Add-U32 $cebk 0
    Add-U16 $cebk 1; $cebk.Add([byte]0); $cebk.Add([byte]0); Add-U32 $cebk 0
    $a = ($shape -band 3) -shl 14
    $b = ($size -band 3) -shl 14
    $c = (($bank -band 15) -shl 12) -bor ($tileIndex -band 1023)
    Add-U16 $cebk $a; Add-U16 $cebk $b; Add-U16 $cebk $c
    $blocks = New-List
    Add-Ascii $blocks 'KBEC'; Add-U32 $blocks (8 + $cebk.Count); Add-Bytes $blocks $cebk.ToArray()
    Add-Ascii $blocks 'LBAL'; Add-U32 $blocks 12; Add-U32 $blocks 0
    Add-Ascii $blocks 'TXEU'; Add-U32 $blocks 12; Add-U32 $blocks 0
    $all = New-List
    Add-Ascii $all 'RECN'
    Add-U16 $all 0xFEFF; Add-U16 $all 0x100
    Add-U32 $all (16 + $blocks.Count)
    Add-U16 $all 16; Add-U16 $all 3
    Add-Bytes $all $blocks.ToArray()
    return ,([byte[]]$all.ToArray())
}

function New-Bcfg {
    $b = New-Object byte[] 32
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('BCFG'), 0, $b, 0, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]20), 0, $b, 4, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]2), 0, $b, 12, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('idle'), 0, $b, 20, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('walk'), 0, $b, 25, 4)
    return ,$b
}

function New-Lz10Literals([byte[]]$raw) {
    if ($raw.Length -eq 0 -or $raw.Length -gt 0xFFFFFF) { throw 'LZ10 literal fixture size is invalid.' }
    $l = New-List
    $l.Add([byte]0x10)
    $l.Add([byte]($raw.Length -band 0xFF))
    $l.Add([byte](($raw.Length -shr 8) -band 0xFF))
    $l.Add([byte](($raw.Length -shr 16) -band 0xFF))
    for ($at = 0; $at -lt $raw.Length; $at += 8) {
        $l.Add([byte]0)
        $end = [Math]::Min($at + 8, $raw.Length)
        for ($i = $at; $i -lt $end; $i++) { $l.Add($raw[$i]) }
    }
    return ,([byte[]]$l.ToArray())
}
