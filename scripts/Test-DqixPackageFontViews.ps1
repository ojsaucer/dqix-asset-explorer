<#
.SYNOPSIS
Exercises the Packages and Game fonts panels: the package member list with stored and decoded sizes,
both package exports, and the real fi/fd font drawn with a string from a game table.
.DESCRIPTION
Real-checkpoint test. The panels are constructed and driven without a visible window, so this proves
the control logic and the exports, not the on-screen layout.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
# The package panel reads a package on a worker (aa79e18). Pump window messages until the chosen
# package and its member list arrive, as the message loop does at run time.
function Wait-Package([DqixPackagePanel]$Panel, [int]$TimeoutMs = 30000) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (($null -eq $Panel.SelectedPackage -or $Panel.MemberCount -eq 0) -and $watch.ElapsedMilliseconds -lt $TimeoutMs) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
}
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\views-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixPackagePanel' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, $Value) { if ($Value -is [array]) { $Value = ($Value.Count -eq 1) -and [bool]$Value[0] }; $Value = [bool]$Value; $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Test-Ink([Drawing.Bitmap]$Image) {
    for ($y = 0; $y -lt $Image.Height; $y++) { for ($x = 0; $x -lt $Image.Width; $x++) { if ($Image.GetPixel($x, $y).R -lt 128) { return $true } } }
    return $false
}

$workspace = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f'
$unpacked = Join-Path $workspace 'UNPACKED'
$pack = Join-Path $unpacked 'data/data/pack_lv5'
if (!(Test-Path -LiteralPath $pack)) { throw 'The prepared workspace pack_lv5 folder is required.' }

# 1. Packages: one real .gp2 opened as a unit.
$panel = [DqixPackagePanel]::new($unpacked)
Assert 'The package panel lists the packages under the workspace' ($panel.PackageCount -ge 10)
$panel.SelectPackage('font_lv5.gp2')
Wait-Package $panel
Assert 'Opening font_lv5.gp2 names a GPC2 package' ($panel.SelectedPackage.Signature -eq 'GPC2')
Assert 'The member list has one row for its one member' ($panel.MemberCount -eq 1)
Assert 'The first member is f8.mes' ($panel.SelectedPackage.Members[0].Name -eq 'f8.mes')
Assert 'The status line reports stored and decoded bytes' ($panel.StatusText -match 'stored byte' -and $panel.StatusText -match 'decoded')
$stored = [int]$panel.SelectedPackage.StoredBytes; $decoded = [int]$panel.SelectedPackage.DecodedBytes
Assert 'The decoded size exceeds the stored size for the compressed member' ($decoded -gt $stored)
$originalDir = Join-Path $run 'package-original'; [void][IO.Directory]::CreateDirectory($originalDir)
$membersDir = Join-Path $run 'package-members'; [void][IO.Directory]::CreateDirectory($membersDir)
$sw = [Diagnostics.Stopwatch]::StartNew()
$copy = $panel.ExportOriginalTo($originalDir)
$sw.Stop()
$originalMs = $sw.ElapsedMilliseconds
$written = Join-Path $copy 'font_lv5.gp2'
Assert 'The original export writes the package under its own name' (Test-Path -LiteralPath $written)
$sourceHash = (Get-FileHash -LiteralPath (Join-Path $pack 'font_lv5.gp2') -Algorithm SHA256).Hash
Assert 'The original export is byte-identical to the source' ((Get-FileHash -LiteralPath $written -Algorithm SHA256).Hash -eq $sourceHash)
$sw = [Diagnostics.Stopwatch]::StartNew()
$members = $panel.ExportMembersTo($membersDir)
$sw.Stop()
$memberMs = $sw.ElapsedMilliseconds
$memberFile = Join-Path $members 'f8.mes'
Assert 'The member export writes the member by its own name' (Test-Path -LiteralPath $memberFile)
Assert 'The exported member is the decoded size' ((Get-Item -LiteralPath $memberFile).Length -eq $decoded)
Assert 'The member export writes a manifest' (Test-Path -LiteralPath (Join-Path $members 'package.json'))
$empty = Join-Path $run 'empty'; [void][IO.Directory]::CreateDirectory($empty)
Assert 'An empty folder lists no package' ($([DqixPackagePanel]::new($empty)).PackageCount -eq 0)
Assert 'The panel refuses to export with nothing selected' $(try { $fresh = [DqixPackagePanel]::new($empty); $fresh.ExportOriginalTo($run); $false } catch { $true })
$panel.Dispose()

# 2. A larger real package, to show stored versus decoded across many members.
$big = [DqixPackagePanel]::new($pack)
$big.SelectPackage('path.gp2')
Wait-Package $big
Assert 'path.gp2 lists all of its members' ($big.MemberCount -eq $big.SelectedPackage.MemberCount -and $big.MemberCount -gt 100)
Assert 'path.gp2 decodes to more bytes than it stores' ($big.SelectedPackage.DecodedBytes -gt $big.SelectedPackage.StoredBytes)
$big.Dispose()

# 3. Game fonts: the real fi/fd pair, drawn with a string from a table.
$fonts = [DqixGameFontPanel]::new($workspace)
Assert 'The font panel decodes both banks' ($fonts.BankCount -eq 2)
$fonts.SetBank('s7')
Assert 'The s7 bank carries 245 glyphs' ($fonts.GlyphCount -eq 245)
Assert 'The cell is 12 pixels tall' ($fonts.CellHeight -eq 12)
Assert 'Ninety single-byte glyphs cover printable ASCII' ($fonts.AsciiGlyphCount -eq 90)
$tablePath = Join-Path $workspace 'TEXTURE_EXPORT/assets/a001477/export/str_fms_en.bin'
if (!(Test-Path -LiteralPath $tablePath)) { throw 'The str_fms_en.bin table is required for the drawn string.' }
$table = [DqixTextTable]::Read([IO.File]::ReadAllBytes($tablePath), $tablePath)
$sample = $null
foreach ($text in $table.Strings) {
    if ($text.Length -lt 6) { continue }
    $skipped = $fonts.SelectedFont.SkippedBytes($text)
    if ($skipped -eq 0) { $sample = $text; break }
}
Assert 'A real table string is drawable with no missing glyph' ($null -ne $sample)
$fonts.SetText($sample)
$image = $fonts.PreviewImage
Assert 'The preview draws a bitmap' ($null -ne $image)
Assert 'The preview is as tall as the cell' ($image.Height -eq 12)
Assert 'The preview is at least as wide as its glyph count' ($image.Width -ge $sample.Length)
Assert 'The preview carries ink' (Test-Ink $image)
$drawn = Join-Path $run 'game-string.png'
$image.Save($drawn, [Drawing.Imaging.ImageFormat]::Png)
Assert 'The drawn string is saved as a PNG' ((Get-Item -LiteralPath $drawn).Length -gt 0)
Assert 'The status line names the cell, the coverage and the PNG export' ($fonts.StatusText -match 'cell 12 px' -and $fonts.StatusText -match 'ASCII' -and $fonts.StatusText -match 'not TTF')
$fontOriginal = Join-Path $run 'font-original'; [void][IO.Directory]::CreateDirectory($fontOriginal)
$fontSheet = Join-Path $run 'font-sheet'; [void][IO.Directory]::CreateDirectory($fontSheet)
$copied = $fonts.ExportOriginalTo($fontOriginal)
Assert 'The font original export writes fi and fd' ((Test-Path -LiteralPath (Join-Path $copied 'fi_s7.bin')) -and (Test-Path -LiteralPath (Join-Path $copied 'fd_s7.bin')))
$sheet = $fonts.ExportSheetTo($fontSheet)
$pngs = @(Get-ChildItem -LiteralPath $sheet -Filter *.png)
Assert 'The font sheet export writes one PNG per glyph' ($pngs.Count -ge 245)
$fonts.Dispose()

[ordered]@{ Status = 'passed'; Assertions = $checks.Count; Sample = $sample; StoredBytes = $stored; DecodedBytes = $decoded
    OriginalExportMs = $originalMs; MemberExportMs = $memberMs; DrawnPng = $drawn; Checks = $checks.ToArray() } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
('PASS: ' + $checks.Count + ' package and font view assertions. Drawn: "' + $sample + '". Evidence: ' + $run)
