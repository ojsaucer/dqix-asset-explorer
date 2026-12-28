<#
.SYNOPSIS
Synthetic tests for texture-member preview binding and per-row common-format export.
.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA with no ROM. Covers BNCG/BNCL, BNSC screens,
NCGR/NCLR, palette swatches, BCFG clip-list CSV/JSON/TXT and table PNG, named refusals
for missing/ambiguous palettes and banks, PNG reload pixel equality, and the All Files,
package and archive member view export hooks. Artifacts stay under %TEMP%.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureMember' -as [type])) {
    . (Join-Path $PSScriptRoot 'CompileAll2.ps1')
}
$run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-texture-member-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name (artifacts: $run)" }
}
function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) { foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) } }
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Align4([int]$v) { return (($v + 3) -band -4) }
function Sha-Bytes([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Save-Bytes([string]$name, [byte[]]$bytes) {
    $path = Join-Path $run $name
    $dir = Split-Path -Parent $path
    if (-not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllBytes($path, $bytes)
    return $path
}
function New-Pixels([byte[]]$nibbles) {
    $b = New-Object byte[] 32
    for ($i = 0; $i -lt $nibbles.Length -and $i -lt 64; $i++) {
        $v = [int]$nibbles[$i] -band 15
        if (($i % 2) -eq 0) { $b[[int]($i / 2)] = $b[[int]($i / 2)] -bor [byte]$v }
        else { $b[[int](($i - 1) / 2)] = $b[[int](($i - 1) / 2)] -bor [byte]($v -shl 4) }
    }
    return ,$b
}
function New-Palette([int]$colorCount) {
    $l = New-List
    Add-Ascii $l 'PALT'
    Add-U32 $l 0
    Add-U32 $l ($colorCount * 2)
    for ($i = 0; $i -lt $colorCount; $i++) {
        $arch = $i % 32
        $c = if ($arch -eq 0) { 0x0000 } elseif ($arch -eq 1) { 0x001F } elseif ($arch -eq 2) { 0x03E0 } else { 0x7C00 }
        if ($i -ge 16 -and $i -lt 32) { $c = 0x7FFF - $c }
        # The PALT test format has no magic at +4 (header words guard against accidental reuse).
        Add-U16 $l $c
    }
    return ,([byte[]]$l.ToArray())
}
function New-Bncg([int]$tiles, [int]$width, [int]$height, [bool]$drawPixels) {
    $l = New-List
    Add-Ascii $l 'CHAR'
    Add-U16 $l $tiles; Add-U16 $l $width; Add-U16 $l $height
    Add-U16 $l 0x7C00
    Add-U32 $l ($tiles * 32)
    for ($t = 0; $t -lt $tiles; $t++) {
        $p = New-Pixels @(($t + 1), 2, 3, 4)
        if (-not $drawPixels) { $p = New-Pixels @(0) }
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
function New-Ncgr([int]$width, [int]$height, [int]$flags) {
    $pixels = New-Object byte[] 64
    $pixels[0] = 0x21
    $pixels[32] = 0x12
    $rahc = New-List
    Add-U16 $rahc $height; Add-U16 $rahc $width
    Add-U32 $rahc 3
    Add-U32 $rahc 0
    Add-U32 $rahc $flags
    Add-U32 $rahc 64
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
function New-Nclr([int]$banks, [int]$bits) {
    $colors = if ($bits -eq 3) { 16 } else { 256 }
    $ttlpBody = New-List
    Add-U32 $ttlpBody $bits
    Add-U32 $ttlpBody 0
    Add-U32 $ttlpBody ($banks * $colors * 2)
    Add-U32 $ttlpBody 16
    $palette = New-Palette ($banks * $colors)
    # ttlpBody color data begins after the TTLP header; take PALT colours from +12.
    for ($i = 0; $i -lt $banks * $colors * 2; $i++) { $ttlpBody.Add($palette[12 + $i]) }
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
function New-Bcfg {
    $b = New-Object byte[] 32
    [Array]::Copy([byte[]](0x42, 0x43, 0x46, 0x47), 0, $b, 0, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]20), 0, $b, 4, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]2), 0, $b, 12, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('idle'), 0, $b, 20, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('walk'), 0, $b, 25, 4)
    return ,$b
}
function New-Narc([string[]]$names, [object[]]$datas) {
    $payload = New-List
    $entries = New-List
    for ($i = 0; $i -lt $names.Length; $i++) {
        $d = [byte[]]$datas[$i]
        $start = $payload.Count
        Add-Bytes $payload $d
        Add-U32 $entries $start
        Add-U32 $entries $payload.Count
    }
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'; Add-U32 $btaf (12 + 8 * $names.Length); Add-U16 $btaf $names.Length; Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()
    $namesTable = New-List
    foreach ($n in $names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $namesTable.Add([byte]$nb.Length); Add-Bytes $namesTable $nb
    }
    $namesTable.Add([byte]0)
    $btnfData = New-List
    Add-U32 $btnfData 8; Add-U16 $btnfData 0; Add-U16 $btnfData 1
    Add-Bytes $btnfData $namesTable.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'; Add-U32 $btnf (8 + $btnfData.Count); Add-Bytes $btnf $btnfData.ToArray()
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'; Add-U32 $gmif (8 + $payload.Count); Add-Bytes $gmif $payload.ToArray()
    $total = 16 + $btaf.Count + $btnf.Count + $gmif.Count
    $out = New-List
    Add-Ascii $out 'NARC'
    Add-U16 $out 0xFFFE; Add-U16 $out 0x0100
    Add-U32 $out $total
    Add-U16 $out 0x10; Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray()
    Add-Bytes $out $btnf.ToArray()
    Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}
function Assert-PngMatchesPreview($Preview, [string]$Path, [string]$Label) {
    Assert "$Label PNG file exists" (Test-Path -LiteralPath $Path -PathType Leaf)
    $bitmap = [Drawing.Bitmap]::new($Path)
    try {
        $hash = [DqixTextureExport]::NativeRgbaHash($bitmap)
        Assert "$Label PNG dimensions match preview" ($bitmap.Width -eq $Preview.Width -and $bitmap.Height -eq $Preview.Height)
        Assert "$Label PNG pixels equal preview pixels" ($hash -ceq $Preview.RgbaSHA256)
    } finally { $bitmap.Dispose() }
    Assert "$Label exported file hash matches ExportPng result" ((Sha-Bytes ([IO.File]::ReadAllBytes($Path))) -ceq $script:lastPngHash)
}
function Wait-PackagePanel($Panel) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($Panel.MemberCount -eq 0 -and [string]::IsNullOrEmpty($Panel.LastError) -and $watch.ElapsedMilliseconds -lt 10000) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    [Windows.Forms.Application]::DoEvents()
}

$tile = New-Bncg 2 2 1 $true
$pal = New-Palette 16
$multiTile = New-Bncg 2 2 1 $true
$multiPal = New-Palette 32
$multiScreen = New-Screen 2 1 @(0, (1 -bor 0x1000))
$screenTiles = New-Bncg 2 2 1 $true
$screenPal = New-Palette 16
$screen = New-Screen 2 1 @(1, 0)
$ncgr = New-Ncgr 2 1 0
$nclr = New-Nclr 1 3
$bcfg = New-Bcfg
# One-tile BNCG for the mixed package fixture: it keeps the strict tile-index-fit screen
# evidence unique to multi.bncg among the package's BNCG members.
$pkgTile = New-Bncg 1 1 1 $true

# 1. BNCG + exact-basename BNCL, export and refusal cases.
$tileSiblings = [Collections.Generic.List[DqixTextureMemberSource]]::new()
$tileSiblings.Add([DqixTextureMemberSource]::new('tile.bncl', $pal))
$preview = [DqixTextureMember]::Read($tile, 'tile.bncg', $tileSiblings)
try {
    Assert 'BNCG reads with an exact-basename BNCL palette' ($preview.Ok -and $preview.Kind -eq 'BNCG' -and $preview.Layout -eq 'tile-sheet' -and $preview.Pairing -eq 'exact-basename' -and $preview.PaletteName -eq 'tile.bncl' -and $preview.Bank -eq '0' -and $preview.Width -eq 16 -and $preview.Height -eq 8)
    $script:lastPngHash = [DqixTextureMember]::ExportPng($preview, (Join-Path $run 'exports\tile.png'))
    Assert-PngMatchesPreview $preview (Join-Path $run 'exports\tile.png') 'BNCG tile'
    $errorText = ''
    try { [void][DqixTextureMember]::ExportPng($preview, (Join-Path $run 'exports\tile.png')) } catch { $errorText = $_.Exception.Message }
    Assert 'PNG export refuses to overwrite an existing file' ($errorText -match 'already holds|already exists')
} finally { $preview.Dispose() }
$noPal = [DqixTextureMember]::Read($tile, 'tile.bncg', [Collections.Generic.List[DqixTextureMemberSource]]::new())
Assert 'BNCG without a palette is refused with the pairing reason' (-not $noPal.Ok -and $noPal.Reason -match 'Missing or ambiguous (BNCL )?palette pairing')
$ambiguousSiblings = [Collections.Generic.List[DqixTextureMemberSource]]::new()
$ambiguousSiblings.Add([DqixTextureMemberSource]::new('other1.bncl', $pal))
$ambiguousSiblings.Add([DqixTextureMemberSource]::new('other2.bncl', $pal))
$ambiguous = [DqixTextureMember]::Read($tile, 'tile.bncg', $ambiguousSiblings)
Assert 'BNCG with two unmatched BNCL palettes is refused, not guessed' (-not $ambiguous.Ok -and $ambiguous.Reason -match 'Missing or ambiguous BNCL palette pairing' -and $ambiguous.Reason -match 'other1\.bncl' -and $ambiguous.Reason -match 'other2\.bncl')

# 2. BNSC screen preview with per-entry banks and exact tileset/palette pairing.
$screenSiblings = [Collections.Generic.List[DqixTextureMemberSource]]::new()
$screenSiblings.Add([DqixTextureMemberSource]::new('screen.bncg', $screenTiles))
$screenSiblings.Add([DqixTextureMemberSource]::new('screen.bncl', $screenPal))
$screenPreview = [DqixTextureMember]::Read($screen, 'screen.bnsc', $screenSiblings)
try {
    Assert 'BNSC screen renders from the paired BNCG and BNCL' ($screenPreview.Ok -and $screenPreview.Kind -eq 'BNSC' -and $screenPreview.Layout -eq 'screen' -and $screenPreview.TilesName -eq 'screen.bncg' -and $screenPreview.PaletteName -eq 'screen.bncl' -and $screenPreview.Width -eq 16 -and $screenPreview.Height -eq 8)
    $script:lastPngHash = [DqixTextureMember]::ExportPng($screenPreview, (Join-Path $run 'exports\screen.png'))
    Assert-PngMatchesPreview $screenPreview (Join-Path $run 'exports\screen.png') 'BNSC screen'
} finally { $screenPreview.Dispose() }
$noScreenTiles = [DqixTextureMember]::Read($screen, 'screen.bnsc', [Collections.Generic.List[DqixTextureMemberSource]]::new())
Assert 'BNSC without tileset and palette is refused with the pairing reason' (-not $noScreenTiles.Ok -and $noScreenTiles.Reason -match 'no tileset pairing is proved')

# 3. Multi-bank palette refuses without evidence, resolves with sibling screen evidence.
$multiSiblings = [Collections.Generic.List[DqixTextureMemberSource]]::new()
$multiSiblings.Add([DqixTextureMemberSource]::new('multi.bncl', $multiPal))
$multiRefused = [DqixTextureMember]::Read($multiTile, 'multi.bncg', $multiSiblings)
Assert 'Multi-bank BNCG palette is refused when no screen binds the banks' (-not $multiRefused.Ok -and $multiRefused.Reason -match 'Ambiguous palette bank binding')
$multiWithScreen = [Collections.Generic.List[DqixTextureMemberSource]]::new()
$multiWithScreen.Add([DqixTextureMemberSource]::new('multi.bncl', $multiPal))
$multiWithScreen.Add([DqixTextureMemberSource]::new('multi.bnsc', $multiScreen))
$multiPreview = [DqixTextureMember]::Read($multiTile, 'multi.bncg', $multiWithScreen)
try {
    Assert 'Sibling screen evidence binds per-tile palette banks' ($multiPreview.Ok -and $multiPreview.Bank -eq 'per-tile-from-screens' -and $multiPreview.Pairing -match 'banks=screen-evidence\(1\)')
    $expectedTiles = [DqixGraphics]::ReadTiles($multiTile)
    $expectedPalette = [DqixGraphics]::ReadPalette($multiPal)
    $expectedBanks = [int[]]@(0, 1)
    $expectedBitmap = [DqixGraphics]::RenderTiles($expectedTiles, $expectedPalette, $expectedBanks)
    try { Assert 'Screen-evidenced preview pixels equal the existing RenderTiles output' ($multiPreview.RgbaSHA256 -ceq [DqixTextureExport]::NativeRgbaHash($expectedBitmap)) }
    finally { $expectedBitmap.Dispose() }
    $script:lastPngHash = [DqixTextureMember]::ExportPng($multiPreview, (Join-Path $run 'exports\multi.png'))
    Assert-PngMatchesPreview $multiPreview (Join-Path $run 'exports\multi.png') 'Multi-bank BNCG'
} finally { $multiPreview.Dispose() }

# 4. NCGR/NCLR native tiles, refusal of display dimensions/linear layouts, palette swatches.
$ncgrSiblings = [Collections.Generic.List[DqixTextureMemberSource]]::new()
$ncgrSiblings.Add([DqixTextureMemberSource]::new('tile.nclr', $nclr))
$ncgrPreview = [DqixTextureMember]::Read($ncgr, 'tile.ncgr', $ncgrSiblings)
try {
    Assert 'NCGR/NCLR reads with explicit native dimensions and NCLR bank 0' ($ncgrPreview.Ok -and $ncgrPreview.Kind -eq 'NCGR' -and $ncgrPreview.Layout -eq 'tile-sheet' -and $ncgrPreview.PaletteName -eq 'tile.nclr' -and $ncgrPreview.Width -eq 16 -and $ncgrPreview.Height -eq 8)
    $script:lastPngHash = [DqixTextureMember]::ExportPng($ncgrPreview, (Join-Path $run 'exports\ncgr.png'))
    Assert-PngMatchesPreview $ncgrPreview (Join-Path $run 'exports\ncgr.png') 'NCGR tiles'
} finally { $ncgrPreview.Dispose() }
$graphicDims = New-Ncgr 0xFFFF 1 0
$dimsRefused = [DqixTextureMember]::Read($graphicDims, 'dim.ncgr', $ncgrSiblings)
Assert 'NCGR with no explicit tile grid is refused instead of guessing dimensions' (-not $dimsRefused.Ok -and $dimsRefused.Reason -match 'NCGR')
$linearNcgr = New-Ncgr 2 1 1
$linearRefused = [DqixTextureMember]::Read($linearNcgr, 'dim.ncgr', $ncgrSiblings)
Assert 'NCGR linear layout is refused' (-not $linearRefused.Ok -and $linearRefused.Reason -match 'linear tile layout')
$palPreview = [DqixTextureMember]::Read($pal, 'tile.bncl', [Collections.Generic.List[DqixTextureMemberSource]]::new())
try {
    Assert 'BNCL palette member renders a direct color swatch' ($palPreview.Ok -and $palPreview.Kind -eq 'BNCL' -and $palPreview.Layout -eq 'palette-swatch' -and $palPreview.Width -eq 256 -and $palPreview.Height -eq 16 -and $palPreview.PaletteColors -eq 16)
    $script:lastPngHash = [DqixTextureMember]::ExportPng($palPreview, (Join-Path $run 'exports\palette.png'))
    Assert-PngMatchesPreview $palPreview (Join-Path $run 'exports\palette.png') 'BNCL palette swatch'
} finally { $palPreview.Dispose() }
$nclrPreview = [DqixTextureMember]::Read($nclr, 'tile.nclr', [Collections.Generic.List[DqixTextureMemberSource]]::new())
try {
    Assert 'NCLR palette member renders a direct color swatch' ($nclrPreview.Ok -and $nclrPreview.Kind -eq 'NCLR' -and $nclrPreview.Layout -eq 'palette-swatch' -and $nclrPreview.PaletteColors -eq 16)
    $script:lastPngHash = [DqixTextureMember]::ExportPng($nclrPreview, (Join-Path $run 'exports\nclr.png'))
    Assert-PngMatchesPreview $nclrPreview (Join-Path $run 'exports\nclr.png') 'NCLR palette swatch'
} finally { $nclrPreview.Dispose() }

# 5. BCFG PNG table export and CSV/JSON/TXT clip-list common-format exports.
$bcfgPreview = [DqixTextureMember]::Read($bcfg, 'demo.bcfg', [Collections.Generic.List[DqixTextureMemberSource]]::new())
try {
    Assert 'BCFG texture member renders the existing table preview' ($bcfgPreview.Ok -and $bcfgPreview.Kind -eq 'BCFG' -and $bcfgPreview.Layout -eq 'bcfg-table' -and $bcfgPreview.TileCount -eq 2)
    $script:lastPngHash = [DqixTextureMember]::ExportPng($bcfgPreview, (Join-Path $run 'exports\bcfg.png'))
    Assert-PngMatchesPreview $bcfgPreview (Join-Path $run 'exports\bcfg.png') 'BCFG table'
} finally { $bcfgPreview.Dispose() }
$bcfgText = [DqixBcfgPreview]::Read($bcfg, 'demo.bcfg')
Assert 'BCFG parser returns both clip names' ($bcfgText.Status -eq 'ok' -and $bcfgText.ClipCount -eq 2 -and $bcfgText.ClipNames[0] -eq 'idle' -and $bcfgText.ClipNames[1] -eq 'walk')
$unsafeStem = [DqixTextureMember]::SafeStem('ms04_??anatos.bcfg')
Assert 'Export dialog default stems replace characters Windows rejects' ($unsafeStem -notmatch '[?*<>:"/\\|]' -and $unsafeStem -match '^ms04_+anatos$' -and [DqixTextureMember]::SafeStem('CON.bnsc') -eq '_CON')
$csvHash = $bcfgText.ExportClipList((Join-Path $run 'exports\bcfg-clips.csv'), 'csv')
$jsonHash = $bcfgText.ExportClipList((Join-Path $run 'exports\bcfg-clips.json'), 'json')
$txtHash = $bcfgText.ExportClipList((Join-Path $run 'exports\bcfg-clips.txt'), 'txt')
Assert 'BCFG CSV clip list has header, both clips and named limitation' ((Test-Path (Join-Path $run 'exports\bcfg-clips.csv')) -and ([IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.csv'))) -match 'clip_index,clip_name' -and ([IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.csv'))) -match 'walk' -and ([IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.csv'))) -match 'not decoded')
$jsonObj = [IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.json')) | ConvertFrom-Json
Assert 'BCFG JSON clip list parses with clips and limitation' ($jsonObj.Kind -eq 'dqix-bcfg-clip-list' -and $jsonObj.ClipCount -eq 2 -and $jsonObj.Clips[1].clip_name -eq 'walk' -and $jsonObj.Limitation -match 'not decoded')
Assert 'BCFG TXT clip list names both clips and header' (([IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.txt'))) -match 'clip_count=2' -and ([IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.txt'))) -match 'idle' -and ([IO.File]::ReadAllText((Join-Path $run 'exports\bcfg-clips.txt'))) -match 'walk')
Assert 'BCFG clip export hashes match written files' ($csvHash -ceq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $run 'exports\bcfg-clips.csv')))) -and $jsonHash -ceq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $run 'exports\bcfg-clips.json')))) -and $txtHash -ceq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $run 'exports\bcfg-clips.txt')))))
$bcfgPanel = [DqixBcfgPreviewPanel]::new()
try {
    $report = $bcfgPanel.ControlReport()
    Assert 'BCFG panel lists its new PNG and clip-list controls' ($report.Contains('ExportBcfgPng') -and $report.Contains('ExportBcfgClipList') -and @([DqixBcfgPreviewPanel]::MissingControls($report)).Count -eq 0)
    Assert 'BCFG panel refuses to export before a package is shown' (-not $bcfgPanel.CanExport)
    [void]$bcfgPanel.ShowBytes($bcfg, 'demo.bcfg')
    Assert 'BCFG panel enables export after a valid package' ($bcfgPanel.CanExport)
    $panelPngHash = $bcfgPanel.ExportDisplayedPng((Join-Path $run 'exports\panel-bcfg.png'))
    $panelCsvHash = $bcfgPanel.ExportDisplayedClipList((Join-Path $run 'exports\panel-bcfg-clips.csv'))
    Assert 'BCFG panel exports PNG and CSV clip list with hashes' ($panelPngHash -ceq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $run 'exports\panel-bcfg.png')))) -and $panelCsvHash -ceq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $run 'exports\panel-bcfg-clips.csv')))))
} finally { $bcfgPanel.Dispose() }
$texturePanel = [DqixTextureMemberPreviewPanel]::new()
try {
    $report = $texturePanel.ControlReport()
    Assert 'Texture member preview panel lists all required controls' (@([DqixTextureMemberPreviewPanel]::MissingControls($report)).Count -eq 0)
    $showPreview = [DqixTextureMember]::Read($tile, 'tile.bncg', $tileSiblings)
    [void]$texturePanel.ShowPreview($showPreview)
    Assert 'Texture member panel shows the preview bitmap' ($texturePanel.LastPreview -ne $null -and $texturePanel.ExportDisplayedPng((Join-Path $run 'exports\panel-tile.png')).Length -eq 64)
    $refusedPanel = [DqixTextureMember]::Read($tile, 'tile.bncg', [Collections.Generic.List[DqixTextureMemberSource]]::new())
    [void]$texturePanel.ShowPreview($refusedPanel)
    $panelRefusal = ''
    try { [void]$texturePanel.ExportDisplayedPng((Join-Path $run 'exports\panel-refused.png')) } catch { $panelRefusal = $_.Exception.Message }
    Assert 'Texture member panel refuses export for a refused preview with its reason' ($panelRefusal -match 'Missing or ambiguous (BNCL )?palette pairing' -and -not (Test-Path (Join-Path $run 'exports\panel-refused.png')))
} finally { $texturePanel.Dispose() }

# 6. Package member panel: new PNG export beside the unchanged raw member export.
$pkgMembers = @('tile.bncg', 'tile.bncl', 'multi.bncg', 'multi.bncl', 'multi.bnsc', 'screen.bnsc', 'screen.bncg', 'screen.bncl', 'demo.bcfg', 'amb.bncg')
$pkgDatas = @($pkgTile, $pal, $multiTile, $multiPal, $multiScreen, $screen, $pkgTile, $screenPal, $bcfg, $pkgTile)
$packageBytes = New-Narc -names $pkgMembers -datas $pkgDatas
$pkgRoot = Join-Path $run 'pkg-root'
[void][IO.Directory]::CreateDirectory($pkgRoot)
$pkgPath = Save-Bytes 'pkg-root\demo.narc' $packageBytes
$packagePanel = [DqixPackagePanel]::new($pkgRoot)
try {
    $packagePanel.SelectPackagePath($pkgPath)
    Wait-PackagePanel $packagePanel
    Assert 'Package panel loads the synthetic package members' ($packagePanel.MemberCount -eq $pkgMembers.Length)
    $packagePanel.SelectMember('tile.bncg')
    $pkgRead = $packagePanel.ReadSelectedTextureMember()
    try {
        Assert 'Package panel preview resolves the sibling BNCL member' ($pkgRead.Ok -and $pkgRead.PaletteName -eq 'tile.bncl')
    } finally { $pkgRead.Dispose() }
    [void][IO.Directory]::CreateDirectory((Join-Path $run 'pkg-png-out'))
    $pkgPng = $packagePanel.ExportSelectedMemberPngTo((Join-Path $run 'pkg-png-out'))
    $pkgPreview = $packagePanel.ReadSelectedTextureMember()
    try {
        $script:lastPngHash = (Sha-Bytes ([IO.File]::ReadAllBytes($pkgPng)))
        Assert-PngMatchesPreview $pkgPreview $pkgPng 'Package panel PNG'
    } finally { $pkgPreview.Dispose() }
    [void][IO.Directory]::CreateDirectory((Join-Path $run 'pkg-raw-out'))
    $rawOut = $packagePanel.ExportSelectedMemberTo((Join-Path $run 'pkg-raw-out'))
    $rawFiles = @(Get-ChildItem -LiteralPath $rawOut -File -Recurse)
    Assert 'Package panel raw member export remains unchanged beside PNG export' ($rawFiles.Count -eq 1 -and (Sha-Bytes ([IO.File]::ReadAllBytes($rawFiles[0].FullName))) -ceq (Sha-Bytes $pkgTile))
    $packagePanel.SelectMember('multi.bncg')
    $multiPkgPngPath = Join-Path $run 'exports\package-multi.png'
    $multiPkgPng = $packagePanel.ExportSelectedMemberPng($multiPkgPngPath)
    $multiPkgPreview = $packagePanel.ReadSelectedTextureMember()
    try {
        $script:lastPngHash = (Sha-Bytes ([IO.File]::ReadAllBytes($multiPkgPngPath)))
        Assert 'Package panel export resolves multi-bank tile PNG from a sibling screen' ($multiPkgPreview.Ok -and $multiPkgPng -ceq $script:lastPngHash)
        Assert-PngMatchesPreview $multiPkgPreview $multiPkgPngPath 'Package panel multi-bank PNG'
    } finally { $multiPkgPreview.Dispose() }
    $packagePanel.SelectMember('amb.bncg')
    $pkgRefusal = ''
    try { [void]$packagePanel.ExportSelectedMemberPng((Join-Path $run 'exports\package-refused.png')) } catch { $pkgRefusal = $_.Exception.Message }
    Assert 'Package panel refuses a texture with no proven palette and names the reason' ($pkgRefusal -match 'Missing or ambiguous (BNCL )?palette pairing' -and -not (Test-Path (Join-Path $run 'exports\package-refused.png')))
    Assert 'Package panel exposes the PNG export button' (@($packagePanel.Controls.Find('ExportPackageMemberPng', $true)).Count -ge 1)
} finally { $packagePanel.Dispose() }

# 7. Archive member browser: PNG export beside the raw member export.
$archiveRoot = Join-Path $run 'archive-root'
[void][IO.Directory]::CreateDirectory($archiveRoot)
$archivePath = Save-Bytes 'archive-root\demo.narc' $packageBytes
$browser = [DqixAllFilesBrowser]::new(64)
$memberViews = [Collections.Generic.List[DqixArchiveMemberView]]::new()
for ($i = 0; $i -lt $pkgMembers.Length; $i++) {
    $view = [DqixArchiveMemberView]::new()
    $view.Path = $pkgMembers[$i]
    $view.Description = $pkgMembers[$i] + ' synthetic member'
    $view.Data = [byte[]]$pkgDatas[$i]
    $memberViews.Add($view)
}
$browser.ArchiveMemberProvider = [Func[string, Collections.Generic.List[DqixArchiveMemberView]]] { param($path) $memberViews }
$browser.ArchiveMemberExporter = [Func[string, DqixArchiveMemberView, string, string]] {
    param($path, $member, $destination)
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $destination))
    [IO.File]::WriteAllBytes($destination, $member.Data)
    return (Sha-Bytes $member.Data)
}
$browser.LoadFromRoot($archiveRoot)
$browser.SelectIndex(0)
$browser.SelectArchiveMember('tile.bncg')
$archivePng = Join-Path $run 'exports\archive-tile.png'
$archiveHash = $browser.ExportSelectedArchiveMemberPng($archivePng)
Assert 'Archive member view exposes the PNG export button' (@($browser.Controls.Find('ExportArchiveMemberPng', $true)).Count -ge 1)
$archivePreview = [DqixTextureMember]::Read($pkgTile, 'tile.bncg', $tileSiblings)
try {
    $script:lastPngHash = $archiveHash
    Assert-PngMatchesPreview $archivePreview $archivePng 'Archive member PNG'
} finally { $archivePreview.Dispose() }
$rawMemberPath = Join-Path $run 'exports\archive-tile-raw.bncg'
$rawMemberHash = $browser.ExportSelectedArchiveMember($rawMemberPath)
Assert 'Archive raw member export still writes the raw member bytes' ($rawMemberHash -ceq (Sha-Bytes $pkgTile) -and (Sha-Bytes ([IO.File]::ReadAllBytes($rawMemberPath))) -ceq (Sha-Bytes $pkgTile))
$browser.SelectArchiveMember('multi.bncg')
$archiveMulti = Join-Path $run 'exports\archive-multi.png'
$archiveMultiHash = $browser.ExportSelectedArchiveMemberPng($archiveMulti)
Assert 'Archive member view exports screen-evidenced multi-bank tile PNG' ((Test-Path $archiveMulti) -and $archiveMultiHash -ceq (Sha-Bytes ([IO.File]::ReadAllBytes($archiveMulti))))
$browser.SelectArchiveMember('amb.bncg')
$archiveRefusal = $browser.ExportSelectedArchiveMemberPng((Join-Path $run 'exports\archive-refused.png'))
Assert 'Archive member view refuses a texture with no proven palette and reports why' ($null -eq $archiveRefusal -and $browser.StatusText -match 'Missing or ambiguous (BNCL )?palette pairing' -and -not (Test-Path (Join-Path $run 'exports\archive-refused.png')))

# 8. All Files browser row export through a minimal synthetic NDS ROM and inventory JSON.
$rootNames = @('tile.bncg', 'tile.bncl', 'multi.bncg', 'multi.bncl', 'multi.bnsc', 'screen.bnsc', 'screen.bncg', 'screen.bncl', 'demo.bcfg', 'amb.bncg', 'other1.bncl', 'other2.bncl')
$rootDatas = @($tile, $pal, $multiTile, $multiPal, $multiScreen, $screen, $screenTiles, $screenPal, $bcfg, $tile, $pal, $pal)
# Each inventory folder is one pairing group, like the real PAC folders: strict tile-index-fit
# screens only see their own tileset and palette candidates.
$rootPaths = @('tiles/tile.bncg', 'tiles/tile.bncl', 'multi/multi.bncg', 'multi/multi.bncl', 'multi/multi.bnsc', 'screen/screen.bnsc', 'screen/screen.bncg', 'screen/screen.bncl', 'bcfg/demo.bcfg', 'amb/amb.bncg', 'amb/other1.bncl', 'amb/other2.bncl')
$childData = [Text.Encoding]::ASCII.GetBytes('CHILD')
$rootSub = New-List
foreach ($n in $rootNames) { $nb = [Text.Encoding]::ASCII.GetBytes($n); $rootSub.Add([byte]$nb.Length); Add-Bytes $rootSub $nb }
$rootSub.Add([byte]0x83); Add-Ascii $rootSub 'sub'; Add-U16 $rootSub 0xF001; $rootSub.Add([byte]0)
$childSub = New-List
$xb = [Text.Encoding]::ASCII.GetBytes('x.bin'); $childSub.Add([byte]$xb.Length); Add-Bytes $childSub $xb; $childSub.Add([byte]0)
$fnt = New-List
Add-U32 $fnt 16; Add-U16 $fnt 0; Add-U16 $fnt 2
Add-U32 $fnt (16 + $rootSub.Count); Add-U16 $fnt 8; Add-U16 $fnt 0
Add-Bytes $fnt $rootSub.ToArray(); Add-Bytes $fnt $childSub.ToArray()
$fntBytes = [byte[]]$fnt.ToArray()
$fileData = @()
foreach ($d in $rootDatas) { $fileData += ,([byte[]]$d) }
$fileData += ,([byte[]]$childData)
$arm9 = New-Object byte[] 0x40; $arm7 = New-Object byte[] 0x40
for ($i = 0; $i -lt 0x40; $i++) { $arm9[$i] = [byte](0xA0 + ($i % 16)); $arm7[$i] = [byte](0x50 + ($i % 16)) }
$y9 = New-Object byte[] 32; [Array]::Copy([BitConverter]::GetBytes([int]9), 0, $y9, 24, 4)
$fntOff = 0x2A0
$fatOff = Align4 ($fntOff + $fntBytes.Length)
$dataStart = Align4 ($fatOff + 8 * $fileData.Length)
$cursor = $dataStart
$fatEntries = New-List
$starts = New-Object int[] $fileData.Length
for ($i = 0; $i -lt $fileData.Length; $i++) {
    $d = [byte[]]$fileData[$i]
    $starts[$i] = $cursor
    Add-U32 $fatEntries $cursor
    $cursor += $d.Length
    Add-U32 $fatEntries $cursor
}
$fatBytes = [byte[]]$fatEntries.ToArray()
$rom = New-Object byte[] $cursor
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('DQIXTEST'), 0, $rom, 0, 8)
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $rom, 12, 4)
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $rom, 16, 2)
function Set-RomU32([byte[]]$b, [int]$off, [long]$v) { [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4) }
Set-RomU32 $rom 0x20 0x200; Set-RomU32 $rom 0x2C $arm9.Length
Set-RomU32 $rom 0x30 0x240; Set-RomU32 $rom 0x3C $arm7.Length
Set-RomU32 $rom 0x40 $fntOff; Set-RomU32 $rom 0x44 $fntBytes.Length
Set-RomU32 $rom 0x48 $fatOff; Set-RomU32 $rom 0x4C $fatBytes.Length
Set-RomU32 $rom 0x50 0x280; Set-RomU32 $rom 0x54 $y9.Length
Set-RomU32 $rom 0x68 0
[Array]::Copy($arm9, 0, $rom, 0x200, $arm9.Length)
[Array]::Copy($arm7, 0, $rom, 0x240, $arm7.Length)
[Array]::Copy($y9, 0, $rom, 0x280, $y9.Length)
[Array]::Copy($fntBytes, 0, $rom, $fntOff, $fntBytes.Length)
[Array]::Copy($fatBytes, 0, $rom, $fatOff, $fatBytes.Length)
for ($i = 0; $i -lt $fileData.Length; $i++) { $d = [byte[]]$fileData[$i]; [Array]::Copy($d, 0, $rom, $starts[$i], $d.Length) }
$romPath = Save-Bytes 'rom\synthetic.nds' $rom
$workspace = Join-Path $run 'allfiles-workspace'
[void][IO.Directory]::CreateDirectory($workspace)
$entries = [Collections.Generic.List[object]]::new()
for ($i = 0; $i -lt $rootNames.Length; $i++) {
    $name = $rootNames[$i]
    $ext = [IO.Path]::GetExtension($name).TrimStart('.').ToUpperInvariant()
    $fmt = if ($ext -eq 'BNCG' -or $ext -eq 'BNCL' -or $ext -eq 'BNSC' -or $ext -eq 'NCGR' -or $ext -eq 'NCLR' -or $ext -eq 'BCFG') { $ext } else { 'unknown' }
    $entries.Add([ordered]@{
        OriginalFilename = $name; ResourceId = ('fat:' + $i); SourceContainer = 'ROM'; OriginalPath = $rootPaths[$i]
        Offset = $starts[$i]; CompressedSize = $rootDatas[$i].Length; DecompressedSize = $rootDatas[$i].Length
        DetectedFormat = $fmt; DetectionConfidence = 'verified'; ResourceCategory = 'texture-member'
        ParentResourceId = ''; ChildCount = 0; ExtractionAvailability = 'on-demand'; ParsingStatus = 'parsed'
        IdentificationStatus = 'identified'; WorkspacePath = ''; Size = $rootDatas[$i].Length
        SHA256 = (Sha-Bytes $rootDatas[$i]); Signature = ''; ParseMessage = ''; DuplicateOf = ''; Depth = 0; Layer = 'rom'; Note = ''
    })
}
$inventory = [ordered]@{ SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; Entries = $entries }
$invPath = Save-Bytes 'allfiles-workspace\UNIVERSAL_INVENTORY\universal-inventory.json' ([Text.Encoding]::UTF8.GetBytes(($inventory | ConvertTo-Json -Depth 6)))
$pageForm = New-Object Windows.Forms.Form
$pageForm.Name = 'TextureMemberExportTestForm'; $pageForm.ShowInTaskbar = $false; $pageForm.StartPosition = 'Manual'; $pageForm.Location = New-Object Drawing.Point(-20000, -20000); $pageForm.Size = New-Object Drawing.Size(1360, 900)
$page = [Dqix.Working.AllFilesPage]::new()
$pageForm.Controls.Add($page)
try {
    [void]$pageForm.Handle; [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()
    $page.SetWorkspace($workspace)
    $page.SetInventoryPath($invPath)
    $page.SetRomPath($romPath)
    Assert 'All Files page loads the synthetic texture-member inventory' ($page.LoadInventory($invPath) -and $page.IsLoaded -and $page.Inventory.Entries.Count -eq $rootNames.Length)
    $tileRow = $page.Inventory.Find('fat:0')
    Assert 'All Files row selection enables the PNG export button for BNCG' ($page.SelectRowById('fat:0') -and (@($page.Controls.Find('ExportTextureMemberPng', $true))[0].Enabled))
    $allPng = Join-Path $run 'exports\allfiles-tile.png'
    $allPreview = $page.ReadTextureMember($tileRow)
    try {
        $allHash = $page.ExportTexturePng($tileRow, $allPng)
        $script:lastPngHash = $allHash
        Assert 'All Files PNG export matches the preview pixels' ($allPreview.Ok -and (Test-Path $allPng))
        $allBitmap = [Drawing.Bitmap]::new($allPng)
        try { Assert 'All Files exported PNG reloads with equal pixel hash' ([DqixTextureExport]::NativeRgbaHash($allBitmap) -ceq $allPreview.RgbaSHA256) }
        finally { $allBitmap.Dispose() }
    } finally { $allPreview.Dispose() }
    $multiRow = $page.Inventory.Find('fat:2')
    $allMultiPng = Join-Path $run 'exports\allfiles-multi.png'
    Assert 'All Files row export resolves multi-bank tile with sibling screen evidence' (($page.ExportTexturePng($multiRow, $allMultiPng)).Length -eq 64 -and (Test-Path $allMultiPng))
    $screenRow = $page.Inventory.Find('fat:5')
    $allScreenPng = Join-Path $run 'exports\allfiles-screen.png'
    Assert 'All Files row export renders a BNSC screen' (($page.ExportTexturePng($screenRow, $allScreenPng)).Length -eq 64 -and (Test-Path $allScreenPng))
    $bcfgRow = $page.Inventory.Find('fat:8')
    Assert 'All Files row selection enables clip-list export only for BCFG' ($page.SelectRowById('fat:8') -and (@($page.Controls.Find('ExportTextureMemberClips', $true))[0].Enabled))
    $allBcfgPng = Join-Path $run 'exports\allfiles-bcfg.png'
    Assert 'All Files row exports BCFG table PNG' (($page.ExportTexturePng($bcfgRow, $allBcfgPng)).Length -eq 64 -and (Test-Path $allBcfgPng))
    $allCsv = Join-Path $run 'exports\allfiles-bcfg.csv'
    $allJson = Join-Path $run 'exports\allfiles-bcfg.json'
    $allTxt = Join-Path $run 'exports\allfiles-bcfg.txt'
    Assert 'All Files row exports BCFG CSV clip list' ($page.ExportTextureClips($bcfgRow, $allCsv).Length -eq 64 -and ([IO.File]::ReadAllText($allCsv)) -match 'walk')
    Assert 'All Files row exports BCFG JSON clip list' ($page.ExportTextureClips($bcfgRow, $allJson).Length -eq 64 -and (([IO.File]::ReadAllText($allJson)) | ConvertFrom-Json).ClipCount -eq 2)
    Assert 'All Files row exports BCFG TXT clip list' ($page.ExportTextureClips($bcfgRow, $allTxt).Length -eq 64 -and ([IO.File]::ReadAllText($allTxt)) -match 'idle')
    $ambRow = $page.Inventory.Find('fat:9')
    $allRefusal = ''
    try { [void]$page.ExportTexturePng($ambRow, (Join-Path $run 'exports\allfiles-refused.png')) } catch { $allRefusal = $_.Exception.Message }
    Assert 'All Files PNG export refuses a texture whose palette is ambiguous and names the reason' ($allRefusal -match 'Missing or ambiguous (BNCL )?palette pairing' -and -not (Test-Path (Join-Path $run 'exports\allfiles-refused.png')))
    Assert 'All Files page still keeps the raw Extract selected button' (@($page.Controls.Find('ExtractSelectedFiles', $true)).Count -ge 1)
} finally { $page.Dispose(); $pageForm.Dispose() }

Write-Output ('PASS: ' + $checks.Count + ' texture-member export assertions. Artifacts: ' + $run)
