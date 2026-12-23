# Synthetic checks for the script DAT param preview reader and panel. No ROM or workspace is read.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-scriptdat-preview-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ($null -eq ('DqixScriptDatPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Put16([byte[]]$b, [int]$at, [int]$v) {
    $b[$at] = [byte]($v -band 0xFF)
    $b[$at + 1] = [byte](($v -shr 8) -band 0xFF)
}
function Put32([byte[]]$b, [int]$at, [long]$v) {
    [uint32]$u = [uint32]($v -band 0xFFFFFFFF)
    $b[$at] = [byte]($u -band 0xFF)
    $b[$at + 1] = [byte](($u -shr 8) -band 0xFF)
    $b[$at + 2] = [byte](($u -shr 16) -band 0xFF)
    $b[$at + 3] = [byte](($u -shr 24) -band 0xFF)
}

# Synthetic 2,417-byte param DAT: 99 x 24-byte level rows, 1-byte move count, 10 x 4-byte slots.
[byte[]]$sample = New-Object byte[] 2417
for ($level = 1; $level -le 99; $level++) {
    $at = 24 * ($level - 1)
    Put32 $sample $at (7000 + $level)
    Put32 $sample ($at + 4) 255
    Put16 $sample ($at + 8) (100 + $level)
    Put16 $sample ($at + 10) (500 + $level)
    Put16 $sample ($at + 12) (300 + $level)
    $sample[$at + 14] = [byte](1 + (($level - 1) % 3))
    Put32 $sample ($at + 15) (60000 + $level)
    Put32 $sample ($at + 19) (2000 + $level)
    $sample[$at + 23] = [byte](1 + (($level - 1) % 10))
}
# Level 1 and level 99 match the p_500.dat values used in the reference check.
Put32 $sample 0 7500
Put32 $sample 4 255
Put16 $sample 8 190
Put16 $sample 10 640
Put16 $sample 12 450
$sample[14] = 1
Put32 $sample 15 63600
Put32 $sample 19 2490
$sample[23] = 1
$at99 = 24 * 98
Put32 $sample $at99 15066
Put32 $sample ($at99 + 4) 255
Put16 $sample ($at99 + 8) 304
Put16 $sample ($at99 + 10) 1286
Put16 $sample ($at99 + 12) 675
$sample[$at99 + 14] = 3
Put32 $sample ($at99 + 15) 168637
Put32 $sample ($at99 + 19) 6602
$sample[$at99 + 23] = 10
$sample[2376] = 2
Put16 $sample 2377 94
$sample[2379] = 24
$sample[2380] = 1
Put16 $sample 2381 266
$sample[2383] = 33
$sample[2384] = 0

$p = [DqixScriptDatPreview]::Read($sample, 'p_500.dat')
Assert 'DAT parses 99 level rows and 2 move rows' ($p.Status -eq 'ok' -and $p.Family -eq 'script-dat' -and $p.Rows.Count -eq 101 -and $p.Records -eq 101 -and $p.LevelRows -eq 99 -and $p.MoveRows -eq 2 -and $p.MoveCount -eq 2)
Assert 'DAT has 14 columns' ($p.Columns.Count -eq 14 -and $p.Columns[0] -eq 'kind' -and $p.Columns[13] -eq 'announce_learn')
Assert 'DAT level 1 keeps the proved fields' ($p.Rows[0][0] -eq 'level' -and $p.Rows[0][1] -eq '1' -and $p.Rows[0][2] -eq '7500' -and $p.Rows[0][3] -eq '255' -and $p.Rows[0][4] -eq '190' -and $p.Rows[0][5] -eq '640' -and $p.Rows[0][6] -eq '450' -and $p.Rows[0][7] -eq '1' -and $p.Rows[0][8] -eq '63600' -and $p.Rows[0][9] -eq '2490' -and $p.Rows[0][10] -eq '1')
Assert 'DAT level 99 keeps the proved fields' ($p.Rows[98][0] -eq 'level' -and $p.Rows[98][1] -eq '99' -and $p.Rows[98][2] -eq '15066' -and $p.Rows[98][4] -eq '304' -and $p.Rows[98][5] -eq '1286' -and $p.Rows[98][6] -eq '675' -and $p.Rows[98][7] -eq '3' -and $p.Rows[98][8] -eq '168637' -and $p.Rows[98][9] -eq '6602' -and $p.Rows[98][10] -eq '10')
Assert 'DAT move rows carry id, level and announce' ($p.Rows[99][0] -eq 'move' -and $p.Rows[99][11] -eq '94' -and $p.Rows[99][12] -eq '24' -and $p.Rows[99][13] -eq 'yes' -and $p.Rows[100][11] -eq '266' -and $p.Rows[100][12] -eq '33' -and $p.Rows[100][13] -eq 'no')
Assert 'DAT layout and note record the reference and field-order disagreement' ($p.Layout -match '99 x 24-byte' -and $p.Note -match 'LoadLegacyBossStats' -and $p.Note -match 'legacy_bosses' -and $p.Note -match 'disagree' -and $p.Note -match 'agility, attack, defense' -and $p.Note -match 'attack, defense, agility' -and $p.Note -match '4C 1D 00 00' -and $p.Note -match 'max_hp 7500' -and $p.Note -match '49060dd7f1f44797264d44a157acfa60bfc13ab4')
Assert 'DAT describe names the counts' ($p.Describe() -match 'Script DAT param rows' -and $p.Describe() -match '99 level' -and $p.Describe() -match '2 level-up')
Assert 'DAT source hash is present' ($p.SourceSHA256.Length -eq 64)

# A different member uses its own head and level-1 max_hp in the Note.
[byte[]]$otherSample = [byte[]]$sample.Clone()
Put32 $otherSample 0 6500
$p = [DqixScriptDatPreview]::Read($otherSample, 'p_502.dat')
Assert 'DAT note uses the current member head and max_hp' ($p.Status -eq 'ok' -and $p.Note -match '64 19 00 00' -and $p.Note -match 'max_hp 6500' -and $p.Note -notmatch '4C 1D 00 00')

# Named refusals: null, wrong length and a move count above the 10 fixed slots.
$p = [DqixScriptDatPreview]::Read($null, 'missing.dat')
Assert 'null bytes are refused' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no bytes.' -and $p.Rows.Count -eq 0)
[byte[]]$short = New-Object byte[] 2416
$p = [DqixScriptDatPreview]::Read($short, 'short.dat')
Assert 'wrong length is refused' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: param DAT length 2416 is not 2417.')
[byte[]]$tooMany = [byte[]]$sample.Clone()
$tooMany[2376] = 11
$p = [DqixScriptDatPreview]::Read($tooMany, 'moves.dat')
Assert 'move count above 10 is refused' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: level-up move count 11 is above 10.')
$p = [DqixScriptDatPreview]::Refuse('x.dat', 'refused: test')
Assert 'direct refusal keeps its reason' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: test' -and $p.Describe() -match 'refused: test')

# Headless panel: grid, controls, bitmap, export, refusal clearing and loose-file member path.
$panel = New-Object DqixScriptDatPreviewPanel
$shown = $panel.ShowDat($sample, 'p_500.dat')
Assert 'panel shows parsed rows' ($shown.Status -eq 'ok' -and $panel.RowCount -eq 101)
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'ScriptDatPreviewGrid' -and [DqixScriptDatPreviewPanel]::MissingControls($report).Count -eq 0)
$bmp = $shown.RenderTableBitmap(640, 360, 100)
Assert 'panel preview renders a bitmap' ($null -ne $bmp -and $bmp.Width -eq 640 -and $bmp.Height -eq 360)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'panel export writes a PNG' ((Test-Path -LiteralPath $export.PngPath) -and (![string]::IsNullOrEmpty($export.PngSHA256)))

$refused = $panel.ShowDat($short, 'short.dat')
Assert 'panel refusal clears rows' ($refused.Status -eq 'refused' -and $panel.RowCount -eq 0 -and $refused.Reason -match 'is not 2417')

$loose = Join-Path $run 'p_500.dat'
[IO.File]::WriteAllBytes($loose, $sample)
$loosePreview = $panel.ShowMember($loose, 'p_500.dat')
Assert 'panel ShowMember reads a loose DAT file' ($loosePreview.Status -eq 'ok' -and $panel.RowCount -eq 101)
$missing = $panel.ShowMember((Join-Path $run 'missing.pac'), 'p_500.dat')
Assert 'panel ShowMember names a missing archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing')

Write-Host ("Script DAT preview checks passed: " + $script:passed)
exit 0
