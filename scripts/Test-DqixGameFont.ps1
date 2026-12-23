<#
.SYNOPSIS
Reads the game's own proportional font from the prepared data and proves the glyph table, the cell
size, the character-to-glyph mapping, a rendered game string, and both exports.
.DESCRIPTION
Real-checkpoint test. The USA game ships fi_s7.bin/fd_s7.bin and fi_me.bin/fd_me.bin in
UNPACKED/data/data/pack_lv5. fi 1.1 holds the glyph entries, each with a key (the character code) and
a width and bit offset; fd 1.0 holds one shared MSB-first 1-bit sheet, 12 pixels high. A single-byte
key is the character code itself, so the mapping for 0x21-0x7D is direct; longer keys are tags such as
<c>. Because the sheet is one bit per pixel and neither file carries an outline table, the standard
export is PNG, never TTF.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\gamefont-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixGameFont' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}

$workspace = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f'
$pack = Join-Path $workspace 'UNPACKED/data/data/pack_lv5'
if (!(Test-Path -LiteralPath (Join-Path $pack 'fi_s7.bin'))) { throw 'The prepared s7 font files are required for this suite.' }

# 1. The glyph table and the cell size come from the fi header and the fd header.
$s7 = [DqixGameFont]::ReadBank($workspace, 's7')
Assert 'The s7 bank reads the glyph count its fi header declares' ($s7.GlyphCount -eq 245)
Assert 'The cell is 12 pixels high' ($s7.CellHeight -eq 12)
Assert 'The shared sheet is 1312 bits wide with a 164-byte row' ($s7.SheetWidthBits -eq 1312 -and $s7.PitchBytes -eq 164)
Assert 'The kerning table has 22 pairs' ($s7.KerningPairCount -eq 22)
Assert 'Ninety single-byte keys are printable ASCII' ($s7.AsciiGlyphCount -eq 90)
Assert 'The rest of the keys are multi-byte tags' ($s7.TagGlyphCount -eq 155)
$me = [DqixGameFont]::ReadBank($workspace, 'me')
Assert 'The me bank reads 242 glyphs on a 1600-bit sheet' ($me.GlyphCount -eq 242 -and $me.SheetWidthBits -eq 1600 -and $me.CellHeight -eq 12)
Assert 'The me bank has 105 kerning pairs' ($me.KerningPairCount -eq 105)

# 2. The character-to-glyph mapping: every printable ASCII byte is a key.
$missing = @()
for ($c = 0x21; $c -le 0x7D; $c++) { if ($null -eq $s7.Find([string][char]$c)) { $missing += ('0x{0:x2}' -f $c) } }
Assert 'Ninety of the ninety-three printable ASCII characters resolve' ($missing.Count -eq 3)
Assert 'The missing three are the quote and the two angle brackets, which are tags' (($missing -join ',') -eq '0x22,0x3c,0x3e')
Assert 'A high ASCII character does not resolve' ($null -eq $s7.Find([string][char]0x7E))
Assert 'The tag <c> resolves to its three key bytes' ($null -ne $s7.Find('<c>') -and $s7.Find('<c>').KeyBytes.Length -eq 3)
$letterA = $s7.Find('A')
Assert 'A glyph records its own width and bit offset inside the sheet' ($letterA.Width -gt 0 -and $letterA.BitOffset -ge 0 -and $letterA.BitOffset + $letterA.Width -le $s7.SheetWidthBits)
$ink = 0; $blank = 0
foreach ($pixel in $letterA.Pixels) { if ($pixel) { $ink++ } else { $blank++ } }
Assert 'The A glyph has both ink and background pixels' ($ink -gt 0 -and $blank -gt 0)

# 3. Draw a real string from a real table with the font.
$tablePath = Join-Path $workspace 'TEXTURE_EXPORT/assets/a001477/export/str_fms_en.bin'
if (!(Test-Path -LiteralPath $tablePath)) { throw 'The str_fms_en.bin table is required to pick a real game string.' }
$table = [DqixTextTable]::Read([IO.File]::ReadAllBytes($tablePath), $tablePath)
$text = $null
foreach ($candidate in $table.Strings) {
    if ($candidate.Length -lt 4) { continue }
    $ok = $true
    foreach ($character in $candidate.ToCharArray()) {
        if ($character -ceq ' ') { continue }
        if ($null -eq $s7.Find([string]$character)) { $ok = $false; break }
    }
    if ($ok) { $text = $candidate; break }
}
Assert 'A real table string resolves completely in the s7 bank' ($null -ne $text)
$expectedWidth = $s7.RenderWidth($text)
$bitmap = $s7.RenderText($text)
Assert 'The string renders to a bitmap with the reported width' ($null -ne $bitmap -and $bitmap.Width -eq $expectedWidth -and $bitmap.Height -eq 12)
$drawn = 0
for ($y = 0; $y -lt $bitmap.Height; $y++) { for ($x = 0; $x -lt $bitmap.Width; $x++) { if ($bitmap.GetPixel($x, $y).ToArgb() -ne [Drawing.Color]::White.ToArgb()) { $drawn++ } } }
Assert 'The rendered string has black ink' ($drawn -gt 0)
$png = Join-Path $run 'game-string.png'
$bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
Assert 'The rendered string was saved as a PNG' ((Test-Path -LiteralPath $png) -and (Get-Item -LiteralPath $png).Length -gt 60)
Assert 'Text with no resolvable key renders nothing' ($null -eq $s7.RenderText([string][char]0x01 + [string][char]0x02))

# 4. Export the original bytes and the standard images.
$out = Join-Path $run 'exports'
[void][IO.Directory]::CreateDirectory($out)
$original = $s7.ExportOriginal($out)
$fiPath = Join-Path $original 'fi_s7.bin'; $fdPath = Join-Path $original 'fd_s7.bin'
Assert 'The original export writes both font files' ((Test-Path -LiteralPath $fiPath) -and (Test-Path -LiteralPath $fdPath))
Assert 'The exported fi bytes are identical to the source' (
    (Get-FileHash -LiteralPath $fiPath -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath (Join-Path $pack 'fi_s7.bin') -Algorithm SHA256).Hash)
Assert 'The exported fd bytes are identical to the source' (
    (Get-FileHash -LiteralPath $fdPath -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath (Join-Path $pack 'fd_s7.bin') -Algorithm SHA256).Hash)
Assert 'The original export writes its mapping metadata' (Test-Path -LiteralPath (Join-Path $original 'font.json'))
$sheet = $s7.ExportSheet($out)
$glyphPngs = @(Get-ChildItem -LiteralPath $sheet -Filter 's7-*.png')
$widths = @($s7.Glyphs | Where-Object { $_.Width -gt 0 })
Assert 'The sheet export writes one PNG per drawable glyph' ($glyphPngs.Count -eq $widths.Count)
Assert 'The sheet export writes the whole sheet as one PNG' (Test-Path -LiteralPath (Join-Path $sheet 'sheet-s7.png'))
Assert 'The sheet export writes its glyph metadata' (Test-Path -LiteralPath (Join-Path $sheet 'glyphs.json'))

# 5. Bad bytes are refused, not guessed.
$fiBytes = [IO.File]::ReadAllBytes((Join-Path $pack 'fi_s7.bin'))
$fdBytes = [IO.File]::ReadAllBytes((Join-Path $pack 'fd_s7.bin'))
$truncated = New-Object byte[] 64
[Array]::Copy($fiBytes, $truncated, 64)
Refused 'A truncated fi file is refused' { [DqixGameFont]::Parse($truncated, $fdBytes, 's7') } 'range|overlap|outside|pass|end'
$wrongSignature = [byte[]]$fiBytes.Clone(); $wrongSignature[0] = [byte][char]'9'
Refused 'A fi file with the wrong signature is refused' { [DqixGameFont]::Parse($wrongSignature, $fdBytes, 's7') } 'signature'
$shortSheet = New-Object byte[] 20
[Array]::Copy($fdBytes, $shortSheet, 20)
Refused 'An fd file whose sheet does not fit is refused' { [DqixGameFont]::Parse($fiBytes, $shortSheet, 's7') } 'sheet|range|geometry'
Refused 'An unknown bank is refused' { [DqixGameFont]::ReadBank($workspace, 'xx') } 'bank'
Refused 'A missing export parent is refused' { $s7.ExportOriginal((Join-Path $run 'absent')) } 'must already exist'

[ordered]@{
    Status = 'passed'; Assertions = $checks.Count
    Bank = $s7.Bank; Glyphs = $s7.GlyphCount; CellHeight = $s7.CellHeight; SheetWidthBits = $s7.SheetWidthBits
    KerningPairs = $s7.KerningPairCount; AsciiGlyphs = $s7.AsciiGlyphCount; TagGlyphs = $s7.TagGlyphCount
    CharacterRange = '0x21-0x7D single-byte keys are the character codes; longer keys are tags'
    Outlines = 'None: the fd sheet is one bit per pixel, so the standard export is PNG, not TTF'
    RenderedString = $text; RenderedPng = $png; RenderedWidth = $expectedWidth
    SheetPng = (Join-Path $sheet 'sheet-s7.png'); OriginalExport = $original; SheetExport = $sheet
    Checks = $checks.ToArray()
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8

'Font s7: {0} glyphs, cell {1} px, sheet {2} bits, {3} ASCII glyphs, {4} tags' -f $s7.GlyphCount, $s7.CellHeight, $s7.SheetWidthBits, $s7.AsciiGlyphCount, $s7.TagGlyphCount
'Drew "{0}" at {1}x12: {2}' -f $text, $expectedWidth, $png
"PASS: $($checks.Count) game-font assertions. Evidence: $run"
