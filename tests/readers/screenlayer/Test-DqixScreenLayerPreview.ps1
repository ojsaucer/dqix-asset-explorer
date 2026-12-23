# Synthetic checks for the LI5 screen-layer preview reader and panel. No ROM or workspace is read.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-screenlayer-preview-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ($null -eq ('DqixScreenLayerPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }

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
function PutAscii([byte[]]$b, [int]$at, [string]$text) {
    $bytes = [Text.Encoding]::ASCII.GetBytes($text)
    [Array]::Copy($bytes, 0, $b, $at, $bytes.Length)
}

# Synthetic LI5: 28-byte header, 3 x 28-byte layer records, 2 x 40-byte middle records,
# 2 x 32-byte name slots and 3 u16 tail values. Length = 28 + 84 + 80 + 64 + 6 = 262.
[byte[]]$sample = New-Object byte[] 262
$sample[0] = [byte][char]'L'; $sample[1] = [byte][char]'I'; $sample[2] = [byte][char]'5'; $sample[3] = 0
Put32 $sample 4 28
$sample[8] = [byte][char]'N'; $sample[9] = [byte][char]'D'; $sample[10] = [byte][char]'S'; $sample[11] = 0
Put32 $sample 0x0C 112
Put32 $sample 0x10 192
Put32 $sample 0x14 256
Put32 $sample 0x18 3
for ($i = 0; $i -lt 3; $i++) {
    $at = 28 + 28 * $i
    for ($c = 0; $c -lt 14; $c++) { Put16 $sample ($at + 2 * $c) (1000 * ($i + 1) + $c) }
}
for ($c = 0; $c -lt 20; $c++) { Put16 $sample (112 + 2 * $c) (4000 + $c) }
for ($c = 0; $c -lt 12; $c++) { Put16 $sample (152 + 2 * $c) (5000 + $c) }
PutAscii $sample 176 'SECOND_MIDDLE_2!'
PutAscii $sample 192 'test_layout'
PutAscii $sample 224 'tmp'
Put16 $sample 256 7
Put16 $sample 258 9
Put16 $sample 260 11

$p = [DqixScreenLayerPreview]::Read($sample, 'test.lia')
Assert 'LI5 parses header and all record sections' ($p.Status -eq 'ok' -and $p.Family -eq 'screen-layer' -and $p.LayerCount -eq 3 -and $p.MiddleCount -eq 2 -and $p.NameSlots -eq 2 -and $p.TailCount -eq 3 -and $p.Records -eq 5 -and $p.StoredLength -eq 262 -and $p.DecodedLength -eq 262)
Assert 'LI5 header offsets are exposed' ($p.LayerTableEnd -eq 112 -and $p.NameBlockStart -eq 192 -and $p.TailStart -eq 256)
Assert 'LI5 has 24 raw record columns' ($p.Columns.Count -eq 24 -and $p.Columns[0] -eq 'kind' -and $p.Columns[1] -eq 'index' -and $p.Columns[2] -eq 'offset' -and $p.Columns[3] -eq 'u00' -and $p.Columns[22] -eq 'u19' -and $p.Columns[23] -eq 'text')
Assert 'LI5 keeps 3 layer records of 14 u16 fields' ($p.LayerRecordValues.Count -eq 3 -and $p.LayerRecordValues[0].Length -eq 14 -and $p.LayerRecordValues[0][0] -eq 1000 -and $p.LayerRecordValues[0][13] -eq 1013 -and $p.LayerRecordValues[2][0] -eq 3000 -and $p.LayerRecordValues[2][13] -eq 3013)
Assert 'LI5 keeps 2 middle records of 20 u16 fields' ($p.MiddleRecordValues.Count -eq 2 -and $p.MiddleRecordValues[0].Length -eq 20 -and $p.MiddleRecordValues[0][0] -eq 4000 -and $p.MiddleRecordValues[0][19] -eq 4019 -and $p.MiddleRecordValues[1][0] -eq 5000)
Assert 'LI5 name slots decode ASCII' ($p.Names.Count -eq 2 -and $p.Names[0] -eq 'test_layout' -and $p.Names[1] -eq 'tmp' -and $p.NameEncodings[0] -eq 'ascii')
Assert 'LI5 tail keeps u16 values' ($p.TailValues.Count -eq 3 -and $p.TailValues[0] -eq 7 -and $p.TailValues[1] -eq 9 -and $p.TailValues[2] -eq 11)
Assert 'LI5 grid rows cover layers then middle records' ($p.Rows.Count -eq 5 -and $p.Rows[0][0] -eq 'layer' -and $p.Rows[0][1] -eq '0' -and $p.Rows[0][2] -eq '0x001C' -and $p.Rows[0][3] -eq '1000' -and $p.Rows[0][16] -eq '1013' -and $p.Rows[0][17] -eq '' -and $p.Rows[3][0] -eq 'middle' -and $p.Rows[3][1] -eq '0' -and $p.Rows[3][2] -eq '0x0070' -and $p.Rows[3][3] -eq '4000' -and $p.Rows[3][22] -eq '4019')
Assert 'LI5 middle row text shows printable bytes' ($p.Rows[4][0] -eq 'middle' -and $p.Rows[4][23] -match 'SECOND_MIDDLE')
Assert 'LI5 layout and render limits are named' ($p.Layout -match '28-byte layer records' -and $p.Layout -match '40-byte middle records' -and $p.RenderLimits -match 'no layer is drawn' -and $p.RenderLimits -match 'no palette/graphics join')
Assert 'LI5 note records the six references and no parser' ($p.Note -match 'a106274e8358f70e2f37ddad5edafc97205ac1cf' -and $p.Note -match 'b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7' -and $p.Note -match 'd2198899ca8f5469e8d72eabc90b93c63cb3de6d' -and $p.Note -match '51dc7350d74e75c1ff252ae351fd226a90908842' -and $p.Note -match '052943b8ee519cea23e8d48d0baac214b489c8f3' -and $p.Note -match '49060dd7f1f44797264d44a157acfa60bfc13ab4' -and $p.Note -match 'No LI5 or \.lia parser')
Assert 'LI5 describe names the counts and limit' ($p.Describe() -match '3 layer record' -and $p.Describe() -match '2 middle record' -and $p.Describe() -match '2 name slot' -and $p.Describe() -match '3 tail' -and $p.Describe() -match 'test_layout' -and $p.Describe() -match 'no layer is drawn')
Assert 'LI5 source hash is present' ($p.SourceSHA256.Length -eq 64)

# A 4-slot name block shifts the tail start but keeps the same layer/middle blocks.
[byte[]]$four = New-Object byte[] 326
[Array]::Copy($sample, 0, $four, 0, 192)
Put32 $four 0x14 320
[Array]::Copy($sample, 192, $four, 192, 64)
PutAscii $four 256 'al_base01'
PutAscii $four 288 'policy'
[Array]::Copy($sample, 256, $four, 320, 6)
$p4 = [DqixScreenLayerPreview]::Read($four, 'four.lia')
Assert 'LI5 four-slot name block is parsed' ($p4.Status -eq 'ok' -and $p4.NameSlots -eq 4 -and $p4.Names.Count -eq 4 -and $p4.Names[2] -eq 'al_base01' -and $p4.Names[3] -eq 'policy' -and $p4.TailStart -eq 320)

# Named refusals: null, short, bad tags, offsets, strides and an odd tail.
$p = [DqixScreenLayerPreview]::Read($null, 'missing.lia')
Assert 'null bytes are refused' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no bytes.' -and $p.Rows.Count -eq 0)
[byte[]]$short = New-Object byte[] 27
$p = [DqixScreenLayerPreview]::Read($short, 'short.lia')
Assert 'short header is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'shorter than the 28-byte header')
[byte[]]$badMagic = [byte[]]$sample.Clone()
$badMagic[0] = [byte][char]'X'
$p = [DqixScreenLayerPreview]::Read($badMagic, 'magic.lia')
Assert 'bad magic is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'no LI5')
[byte[]]$badTag = [byte[]]$sample.Clone()
$badTag[8] = [byte][char]'X'
$p = [DqixScreenLayerPreview]::Read($badTag, 'tag.lia')
Assert 'bad NDS tag is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'no NDS')
[byte[]]$badHeader = [byte[]]$sample.Clone()
Put32 $badHeader 4 27
$p = [DqixScreenLayerPreview]::Read($badHeader, 'header.lia')
Assert 'wrong header size is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'header size 27 is not 28')
[byte[]]$zeroCount = [byte[]]$sample.Clone()
Put32 $zeroCount 0x18 0
$p = [DqixScreenLayerPreview]::Read($zeroCount, 'zero.lia')
Assert 'zero layer count is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'layer count 0 is out of range')
[byte[]]$badEnd = [byte[]]$sample.Clone()
Put32 $badEnd 0x0C 111
$p = [DqixScreenLayerPreview]::Read($badEnd, 'end.lia')
Assert 'wrong layer table end is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'layer table ends at 112 but the next block is at 111')
[byte[]]$badOrder = [byte[]]$sample.Clone()
Put32 $badOrder 0x10 111
$p = [DqixScreenLayerPreview]::Read($badOrder, 'order.lia')
Assert 'descending block offsets are refused' ($p.Status -eq 'refused' -and $p.Reason -match 'block offsets are not ascending')
[byte[]]$badMiddle = [byte[]]$sample.Clone()
Put32 $badMiddle 0x10 113
$p = [DqixScreenLayerPreview]::Read($badMiddle, 'middle.lia')
Assert 'middle block not a multiple of 40 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'middle block is 1 bytes, not a multiple of 40')
[byte[]]$badNames = New-Object byte[] 263
[Array]::Copy($sample, 0, $badNames, 0, 262)
Put32 $badNames 0x14 257
$p = [DqixScreenLayerPreview]::Read($badNames, 'names.lia')
Assert 'name block not a positive multiple of 32 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'name block is empty or not a positive multiple of 32 \(65 bytes\)')
[byte[]]$oddTail = New-Object byte[] 263
[Array]::Copy($sample, 0, $oddTail, 0, 262)
$p = [DqixScreenLayerPreview]::Read($oddTail, 'tail.lia')
Assert 'odd tail is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'tail is an odd number of bytes')
$p = [DqixScreenLayerPreview]::Refuse('x.lia', 'refused: test')
Assert 'direct refusal keeps its reason' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: test' -and $p.Describe() -match 'refused: test')

# Headless panel: grid, controls, bitmap, export, refusal clearing and loose-file path.
$panel = New-Object DqixScreenLayerPreviewPanel
$shown = $panel.ShowLayers($sample, 'test.lia')
Assert 'panel shows parsed record rows' ($shown.Status -eq 'ok' -and $panel.RowCount -eq 5)
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'ScreenLayerPreviewGrid' -and $report -match 'ScreenLayerPreviewSummary' -and $report -match 'ScreenLayerPreviewStatus' -and [DqixScreenLayerPreviewPanel]::MissingControls($report).Count -eq 0)
$bmp = $shown.RenderTableBitmap(640, 360, 100)
Assert 'panel preview renders a bitmap' ($null -ne $bmp -and $bmp.Width -eq 640 -and $bmp.Height -eq 360)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'panel export writes a PNG' ((Test-Path -LiteralPath $export.PngPath) -and (![string]::IsNullOrEmpty($export.PngSHA256)))
$refused = $panel.ShowLayers($short, 'short.lia')
Assert 'panel refusal clears rows' ($refused.Status -eq 'refused' -and $panel.RowCount -eq 0 -and $refused.Reason -match 'shorter than the 28-byte header')
$loose = Join-Path $run 'test.lia'
[IO.File]::WriteAllBytes($loose, $sample)
$loosePreview = $panel.ShowMember($loose, 'test.lia')
Assert 'panel ShowMember reads a loose LI5 file' ($loosePreview.Status -eq 'ok' -and $panel.RowCount -eq 5)
$missing = $panel.ShowMember((Join-Path $run 'missing.gp2'), 'test.lia')
Assert 'panel ShowMember names a missing archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing')

Write-Host ("Screen layer preview checks passed: " + $script:passed)
exit 0
