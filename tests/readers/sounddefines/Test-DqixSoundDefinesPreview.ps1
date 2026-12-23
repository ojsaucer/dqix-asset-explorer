# Synthetic checks for the SADL sound-defines preview reader and panel. No ROM or workspace is read.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-sounddefines-preview-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ($null -eq ('DqixSoundDefinesPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Bytes([string]$Text) { return [Text.Encoding]::UTF8.GetBytes($Text) }

# #define text with tabs, spaces, CRLF, comments, blank lines, a duplicate name and a skipped directive.
$sampleText = "#define WAVE_A`t1`r`n" +
              "#define WAVE_B 2`r`n" +
              "// a comment`r`n" +
              "`r`n" +
              "#define`tWAVE_A`t3`r`n" +
              "#define WAVE_C 4 // trailing comment`r`n" +
              "#pragma once`r`n"
$sample = Bytes $sampleText
$p = [DqixSoundDefinesPreview]::Read($sample, 'test.sadl')
Assert 'SADL parses #define rows' ($p.Status -eq 'ok' -and $p.Family -eq 'sound-defines' -and $p.Rows.Count -eq 4 -and $p.Records -eq 4)
Assert 'SADL counts unique and duplicate names' ($p.UniqueNames -eq 3 -and $p.DuplicateNames -eq 1 -and $p.DuplicateRows -eq 1 -and $p.SkippedLines -eq 1)
Assert 'SADL row 0 keeps line, name and value' ($p.Rows[0][0] -eq '1' -and $p.Rows[0][1] -eq 'WAVE_A' -and $p.Rows[0][2] -eq '1' -and $p.Rows[0][3] -eq 'yes' -and $p.Rows[0][4] -eq '2')
Assert 'SADL row 1 keeps space separator' ($p.Rows[1][0] -eq '2' -and $p.Rows[1][1] -eq 'WAVE_B' -and $p.Rows[1][2] -eq '2' -and $p.Rows[1][3] -eq 'no')
Assert 'SADL row 2 keeps tab after #define and duplicate' ($p.Rows[2][0] -eq '5' -and $p.Rows[2][1] -eq 'WAVE_A' -and $p.Rows[2][2] -eq '3' -and $p.Rows[2][3] -eq 'yes')
Assert 'SADL row 3 strips trailing comment' ($p.Rows[3][0] -eq '6' -and $p.Rows[3][1] -eq 'WAVE_C' -and $p.Rows[3][2] -eq '4' -and $p.Rows[3][3] -eq 'no')
Assert 'SADL note records the reference check' ($p.Note -match 'no SADL reader' -and $p.Note -match '49060dd7f1f44797264d44a157acfa60bfc13ab4')
Assert 'SADL describe names the layout and counts' ($p.Describe() -match 'SADL sound defines' -and $p.Describe() -match '4 row' -and $p.Describe() -match '3 unique')

# The named SADL refusal must stay exact for #pragma text, null, empty and short bytes.
$soundData = Bytes "#pragma once`r`n`r`n#include`t`"G:\\XENLON\\data\\sound\\bgm.sadl`"`r`n"
$p = [DqixSoundDefinesPreview]::Read($soundData, 'sound_data.sadl')
Assert 'sound_data refusal is exact' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no #def header.' -and $p.Rows.Count -eq 0)
Assert 'sound_data describe keeps the refusal' ($p.Describe() -match 'refused: no #def header\.')
$p = [DqixSoundDefinesPreview]::Read($null, 'missing.sadl')
Assert 'null bytes keep the exact refusal' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no #def header.')
$p = [DqixSoundDefinesPreview]::Read((Bytes ''), 'empty.sadl')
Assert 'empty bytes keep the exact refusal' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no #def header.')
$p = [DqixSoundDefinesPreview]::Read((Bytes '#de'), 'short.sadl')
Assert 'short bytes keep the exact refusal' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no #def header.')

# Malformed #define lines and a header with no #define rows are refused with named reasons.
$p = [DqixSoundDefinesPreview]::Read((Bytes "#define ONLYNAME`n"), 'bad.sadl')
Assert 'missing value is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'has no value')
$p = [DqixSoundDefinesPreview]::Read((Bytes "#define`n"), 'bad.sadl')
Assert 'missing name is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'has no name')
$p = [DqixSoundDefinesPreview]::Read((Bytes "#define A 1`nnot a define`n"), 'bad.sadl')
Assert 'non-directive line is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'expected #define')
$p = [DqixSoundDefinesPreview]::Read((Bytes "#def`n#pragma once`n"), 'empty.sadl')
Assert 'header with no rows is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'no #define rows')

# Headless panel: dynamic columns, controls, bitmap render, export and loose-file member path.
$panel = New-Object DqixSoundDefinesPreviewPanel
$shown = $panel.ShowSoundDefines($sample, 'test.sadl')
Assert 'panel shows parsed rows' ($shown.Status -eq 'ok' -and $panel.RowCount -eq 4)
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'SoundDefinesPreviewGrid' -and [DqixSoundDefinesPreviewPanel]::MissingControls($report).Count -eq 0)
$bmp = $shown.RenderTableBitmap(640, 360, 100)
Assert 'panel preview renders a bitmap' ($null -ne $bmp -and $bmp.Width -eq 640 -and $bmp.Height -eq 360)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'panel export writes a PNG' ((Test-Path -LiteralPath $export.PngPath) -and (![string]::IsNullOrEmpty($export.PngSHA256)))

$refused = $panel.ShowSoundDefines($soundData, 'sound_data.sadl')
Assert 'panel keeps the exact refusal and clears rows' ($refused.Status -eq 'refused' -and $refused.Reason -eq 'refused: no #def header.' -and $panel.RowCount -eq 0)

$loose = Join-Path $run 'test.sadl'
[IO.File]::WriteAllBytes($loose, $sample)
$loosePreview = $panel.ShowMember($loose, 'test.sadl')
Assert 'panel ShowMember reads a loose SADL file' ($loosePreview.Status -eq 'ok' -and $panel.RowCount -eq 4)
$missing = $panel.ShowMember((Join-Path $run 'missing.gp2'), 'test.sadl')
Assert 'panel ShowMember names a missing archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing')

Write-Host ("Sound-defines preview checks passed: " + $script:passed)
exit 0
