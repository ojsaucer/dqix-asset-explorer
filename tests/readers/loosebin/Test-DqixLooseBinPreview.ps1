# Synthetic checks for the loose unresolved BIN preview reader and panel. No ROM or workspace is read.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-loosebin-preview-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ($null -eq ('DqixLooseBinPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function New-Buffer([int]$Length) { $b = New-Object byte[] $Length; return ,$b }
function Put16([byte[]]$b, [int]$at, [int]$v) {
    $b[$at] = [byte]($v -band 0xFF)
    $b[$at + 1] = [byte](($v -shr 8) -band 0xFF)
}

# Synthetic mapname.bin: two records; first has a 3-character Shift-JIS word (TE SU TO),
# second has ASCII text. word_2 is 8 in both records.
[byte[]]$map = New-Buffer 23
Put16 $map 0 1
Put16 $map 2 8
Put16 $map 4 6
$map[6] = 0x83; $map[7] = 0x65; $map[8] = 0x83; $map[9] = 0x58; $map[10] = 0x83; $map[11] = 0x67
Put16 $map 12 20207
Put16 $map 14 8
Put16 $map 16 5
$map[18] = [byte][char]'T'; $map[19] = [byte][char]'e'; $map[20] = [byte][char]'s'; $map[21] = [byte][char]'t'; $map[22] = [byte][char]'!'

$p = [DqixLooseBinPreview]::Read($map, 'data/data/bin/mapname.bin')
Assert 'mapname parses two records' ($p.Status -eq 'ok' -and $p.Family -eq 'loose-bin' -and $p.Kind -eq 'mapname.bin' -and $p.Rows.Count -eq 2 -and $p.Records -eq 2 -and $p.StoredLength -eq 23 -and $p.DecodedLength -eq 23)
Assert 'mapname has six raw columns' ($p.Columns.Count -eq 6 -and ($p.Columns -join ',') -eq 'record_index,offset,word_0,word_2,byte_length,text')
Assert 'mapname record 0 decodes strict Shift-JIS' ($p.Rows[0][0] -eq '0' -and $p.Rows[0][1] -eq '0x0000' -and $p.Rows[0][2] -eq '1' -and $p.Rows[0][3] -eq '8' -and $p.Rows[0][4] -eq '6' -and $p.Rows[0][5].Length -eq 3 -and [int][char]$p.Rows[0][5][0] -eq 0x30C6 -and [int][char]$p.Rows[0][5][1] -eq 0x30B9 -and [int][char]$p.Rows[0][5][2] -eq 0x30C8)
Assert 'mapname record 1 keeps raw fields and ASCII text' ($p.Rows[1][0] -eq '1' -and $p.Rows[1][1] -eq '0x000C' -and $p.Rows[1][2] -eq '20207' -and $p.Rows[1][3] -eq '8' -and $p.Rows[1][4] -eq '5' -and $p.Rows[1][5] -eq 'Test!')
Assert 'mapname layout and note record ROM proof and reference limits' ($p.Layout -match 'repeated u16 word_0' -and $p.Note -match 'ROM-proved' -and $p.Note -match '463 records' -and $p.Note -match 'strict Shift-JIS' -and $p.Note -match 'not proved' -and $p.Note -match 'DQ9Recompiled' -and $p.Note -match 'dqix-enhanced' -and $p.Note -match 'does not match' -and $p.Note -match 'No other reference covers it')
Assert 'mapname describe names kind and count' ($p.Describe() -match 'Loose BIN mapname.bin: 2 record\(s\)')
Assert 'mapname source hash and SHA of synthetic bytes are present' ($p.SourceSHA256.Length -eq 64)

# Synthetic mons_dmy.bin: count 2, two u16 monster numbers, two u8 raw values.
[byte[]]$mons = New-Buffer 8
Put16 $mons 0 2
Put16 $mons 2 42
Put16 $mons 4 900
$mons[6] = 16
$mons[7] = 40
$p = [DqixLooseBinPreview]::Read($mons, 'data/data/prm/mons_dmy.bin')
Assert 'mons_dmy parses two records' ($p.Status -eq 'ok' -and $p.Kind -eq 'mons_dmy.bin' -and $p.Rows.Count -eq 2 -and $p.Records -eq 2 -and $p.StoredLength -eq 8)
Assert 'mons_dmy columns stay raw' (($p.Columns -join ',') -eq 'record_index,number_offset,monster_number,byte_value')
Assert 'mons_dmy rows carry ids and values' ($p.Rows[0][0] -eq '0' -and $p.Rows[0][1] -eq '0x0002' -and $p.Rows[0][2] -eq '42' -and $p.Rows[0][3] -eq '16' -and $p.Rows[1][0] -eq '1' -and $p.Rows[1][1] -eq '0x0004' -and $p.Rows[1][2] -eq '900' -and $p.Rows[1][3] -eq '40')
Assert 'mons_dmy layout and note record mon_btldata evidence' ($p.Layout -match 'u16 count, then count x u16 monster_number, then count x u8 byte_value' -and $p.Note -match 'ROM-proved' -and $p.Note -match '438' -and $p.Note -match 'mon_btldata.nat' -and $p.Note -match 'meaning is not proved' -and $p.Note -match 'No reference covers mons_dmy.bin')
Assert 'mons_dmy describe names kind and count' ($p.Describe() -match 'Loose BIN mons_dmy.bin: 2 record\(s\)')

# Synthetic shipMPos.bin: count 2, two 7-byte records with signed s16 fields.
[byte[]]$ship = New-Buffer 16
Put16 $ship 0 2
Put16 $ship 2 20002
$ship[4] = 0
Put16 $ship 5 65454
Put16 $ship 7 65461
Put16 $ship 9 20003
$ship[11] = 1
Put16 $ship 12 23
Put16 $ship 14 65461
$p = [DqixLooseBinPreview]::Read($ship, 'data/data/pack_lv5/minimap.gp2!shipMPos.bin')
Assert 'shipMPos parses two records' ($p.Status -eq 'ok' -and $p.Kind -eq 'shipMPos.bin' -and $p.Rows.Count -eq 2 -and $p.Records -eq 2 -and $p.StoredLength -eq 16)
Assert 'shipMPos columns stay raw' (($p.Columns -join ',') -eq 'record_index,offset,word_0,byte_2,s16_3,s16_5')
Assert 'shipMPos rows carry raw words and signed values' ($p.Rows[0][0] -eq '0' -and $p.Rows[0][1] -eq '0x0002' -and $p.Rows[0][2] -eq '20002' -and $p.Rows[0][3] -eq '0' -and $p.Rows[0][4] -eq '-82' -and $p.Rows[0][5] -eq '-75' -and $p.Rows[1][0] -eq '1' -and $p.Rows[1][1] -eq '0x0009' -and $p.Rows[1][2] -eq '20003' -and $p.Rows[1][3] -eq '1' -and $p.Rows[1][4] -eq '23' -and $p.Rows[1][5] -eq '-75')
Assert 'shipMPos layout and note record real bounds and no reference' ($p.Layout -match 'u16 count, then count x 7-byte records' -and $p.Note -match 'ROM-proved' -and $p.Note -match '204' -and $p.Note -match '30 values' -and $p.Note -match 'meanings are not proved' -and $p.Note -match 'No reference covers shipMPos.bin' -and $p.Note -match 'no nearby index file')

# Claimed paths: exactly the three proved rows, with either archive separator form.
Assert 'Claimed accepts the three proved paths' ([DqixLooseBinPreview]::Claimed('data/data/bin/mapname.bin') -and [DqixLooseBinPreview]::Claimed('data/data/prm/mons_dmy.bin') -and [DqixLooseBinPreview]::Claimed('data/data/pack_lv5/minimap.gp2!shipMPos.bin') -and [DqixLooseBinPreview]::Claimed('data/data/pack_lv5/minimap.gp2/shipMPos.bin') -and [DqixLooseBinPreview]::Claimed('DATA\DATA\BIN\MAPNAME.BIN'))
Assert 'Claimed rejects event placeholders and other unknown bins' (-not [DqixLooseBinPreview]::Claimed('data/data/event/ev01350.gp2!ev01350_en.bin') -and -not [DqixLooseBinPreview]::Claimed('data/data/evspt_lv5/ev21521.gp2!ev21521_en.bin') -and -not [DqixLooseBinPreview]::Claimed('data/data/pack_lv5/fi_s7.bin') -and -not [DqixLooseBinPreview]::Claimed('') -and -not [DqixLooseBinPreview]::Claimed($null))

# The 250-row family: an identical 16-byte event-localization placeholder refuses with evidence and no rows.
[byte[]]$placeholder = [byte[]]@(0,0,0,0,0x10,0,0,0,0,0,0,0,0,0,0,0)
$p = [DqixLooseBinPreview]::Read($placeholder, 'data/data/event/ev01350.gp2!ev01350_en.bin')
Assert 'event placeholder is refused by name' ($p.Status -eq 'refused' -and $p.Kind -eq '' -and $p.Rows.Count -eq 0 -and $p.Columns.Count -eq 0 -and $p.Records -eq 0 -and $p.Reason -match 'event-localization placeholder' -and $p.Reason -match '16-byte' -and $p.Reason -match 'u32 values 0, 16, 0, 0' -and $p.Reason -match 'all 250 census occurrences' -and $p.Reason -match 'not rendered')
Assert 'event placeholder describe is a refusal' ($p.Describe() -match 'Loose BIN refused' -and $p.Describe() -match 'event-localization placeholder')

# Null and unknown shapes are named refusals and render nothing.
$p = [DqixLooseBinPreview]::Read($null, 'missing.bin')
Assert 'null bytes are refused' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no bytes.' -and $p.Rows.Count -eq 0)
[byte[]]$tiny = [byte[]]@(1,2,3,4,5)
$p = [DqixLooseBinPreview]::Read($tiny, 'mystery.bin')
Assert 'unknown shape is refused with length and head bytes' ($p.Status -eq 'refused' -and $p.Reason -match 'no loose BIN layout is proved for mystery.bin' -and $p.Reason -match '5 bytes' -and $p.Reason -match '01 02 03 04 05' -and $p.Rows.Count -eq 0)
$p = [DqixLooseBinPreview]::Refuse('x.bin', 'refused: test')
Assert 'direct refusal keeps its reason' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: test' -and $p.Describe() -match 'refused: test')

# mapname named refusals: short, wrong word_2, zero length, truncated text, NUL, invalid Shift-JIS.
[byte[]]$shortMap = New-Buffer 5
$p = [DqixLooseBinPreview]::Read($shortMap, 'mapname.bin')
Assert 'mapname short header is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'shorter than one 6-byte record header')
[byte[]]$badMap = [byte[]]$map.Clone()
Put16 $badMap 2 9
$p = [DqixLooseBinPreview]::Read($badMap, 'mapname.bin')
Assert 'mapname word_2 other than 8 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'word_2 at \+2 is 9, not 8')
[byte[]]$zeroMap = New-Buffer 6
Put16 $zeroMap 0 1; Put16 $zeroMap 2 8; Put16 $zeroMap 4 0
$p = [DqixLooseBinPreview]::Read($zeroMap, 'mapname.bin')
Assert 'mapname zero byte_length is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'byte_length is 0')
[byte[]]$truncMap = New-Buffer 10
Put16 $truncMap 0 1; Put16 $truncMap 2 8; Put16 $truncMap 4 6
$p = [DqixLooseBinPreview]::Read($truncMap, 'mapname.bin')
Assert 'mapname truncated text is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'text of 6 bytes runs past the member')
[byte[]]$nulMap = New-Buffer 12
Put16 $nulMap 0 1; Put16 $nulMap 2 8; Put16 $nulMap 4 6
$nulMap[6] = [byte][char]'A'; $nulMap[7] = 0; $nulMap[8] = [byte][char]'B'; $nulMap[9] = [byte][char]'C'; $nulMap[10] = [byte][char]'D'; $nulMap[11] = [byte][char]'E'
$p = [DqixLooseBinPreview]::Read($nulMap, 'mapname.bin')
Assert 'mapname NUL in text is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'text contains a NUL byte')
[byte[]]$badSjis = New-Buffer 12
Put16 $badSjis 0 1; Put16 $badSjis 2 8; Put16 $badSjis 4 6
$badSjis[6] = 0x81; $badSjis[7] = 0x7F; $badSjis[8] = [byte][char]'A'; $badSjis[9] = [byte][char]'B'; $badSjis[10] = [byte][char]'C'; $badSjis[11] = [byte][char]'D'
$p = [DqixLooseBinPreview]::Read($badSjis, 'mapname.bin')
Assert 'mapname invalid Shift-JIS is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'text is not strict Shift-JIS')

# mons_dmy named refusals: short, count 0, count above 4096, wrong length.
[byte[]]$shortMons = New-Buffer 3
$p = [DqixLooseBinPreview]::Read($shortMons, 'mons_dmy.bin')
Assert 'mons_dmy short bytes are refused' ($p.Status -eq 'refused' -and $p.Reason -match 'shorter than the 2-byte count and one record')
[byte[]]$zeroMons = New-Buffer 4
$p = [DqixLooseBinPreview]::Read($zeroMons, 'mons_dmy.bin')
Assert 'mons_dmy count 0 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'count 0 is outside 1..4096')
[byte[]]$highMons = New-Buffer 4
Put16 $highMons 0 4097
$p = [DqixLooseBinPreview]::Read($highMons, 'mons_dmy.bin')
Assert 'mons_dmy count above 4096 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'count 4097 is outside 1..4096')
[byte[]]$badMons = New-Buffer 7
Put16 $badMons 0 2
$p = [DqixLooseBinPreview]::Read($badMons, 'mons_dmy.bin')
Assert 'mons_dmy length mismatch is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'length 7 is not 2 \+ 3 \* count \(8\)')

# shipMPos named refusals: short, count 0, count above 4096, wrong length.
[byte[]]$shortShip = New-Buffer 8
$p = [DqixLooseBinPreview]::Read($shortShip, 'shipMPos.bin')
Assert 'shipMPos short bytes are refused' ($p.Status -eq 'refused' -and $p.Reason -match 'shorter than the 2-byte count and one 7-byte record')
[byte[]]$zeroShip = New-Buffer 9
$p = [DqixLooseBinPreview]::Read($zeroShip, 'shipMPos.bin')
Assert 'shipMPos count 0 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'count 0 is outside 1..4096')
[byte[]]$highShip = New-Buffer 9
Put16 $highShip 0 4097
$p = [DqixLooseBinPreview]::Read($highShip, 'shipMPos.bin')
Assert 'shipMPos count above 4096 is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'count 4097 is outside 1..4096')
[byte[]]$badShip = New-Buffer 15
Put16 $badShip 0 2
$p = [DqixLooseBinPreview]::Read($badShip, 'shipMPos.bin')
Assert 'shipMPos length mismatch is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'length 15 is not 2 \+ 7 \* count \(16\)')

# Headless panel: grid, controls, bitmap, export, refusal clearing and member paths.
$panel = New-Object DqixLooseBinPreviewPanel
$shown = $panel.ShowBin($map, 'data/data/bin/mapname.bin')
Assert 'panel shows parsed rows' ($shown.Status -eq 'ok' -and $panel.RowCount -eq 2)
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'LooseBinPreviewGrid' -and $report -match 'LooseBinPreviewSummary' -and $report -match 'LooseBinPreviewStatus' -and [DqixLooseBinPreviewPanel]::MissingControls($report).Count -eq 0)
$bmp = $shown.RenderTableBitmap(640, 360, 100)
Assert 'panel preview renders a bitmap' ($null -ne $bmp -and $bmp.Width -eq 640 -and $bmp.Height -eq 360)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'panel export writes a PNG' ((Test-Path -LiteralPath $export.PngPath) -and (![string]::IsNullOrEmpty($export.PngSHA256)))

$refused = $panel.ShowBin($placeholder, 'data/data/event/ev01350.gp2!ev01350_en.bin')
Assert 'panel refusal clears rows for a placeholder' ($refused.Status -eq 'refused' -and $panel.RowCount -eq 0 -and $refused.Rows.Count -eq 0 -and $refused.Reason -match 'event-localization placeholder')
$refBmp = $refused.RenderTableBitmap(640, 360, 100)
Assert 'refused panel bitmap renders the refusal text only' ($null -ne $refBmp -and $refBmp.Width -eq 640 -and $refBmp.Height -eq 360)
$refBmp.Dispose()

foreach ($item in @(
    @{ Path = 'mapname.bin'; Bytes = $map; Kind = 'mapname.bin'; Rows = 2 },
    @{ Path = 'mons_dmy.bin'; Bytes = $mons; Kind = 'mons_dmy.bin'; Rows = 2 },
    @{ Path = 'shipMPos.bin'; Bytes = $ship; Kind = 'shipMPos.bin'; Rows = 2 })) {
    $loose = Join-Path $run $item.Path
    [IO.File]::WriteAllBytes($loose, $item.Bytes)
    $loosePreview = $panel.ShowMember($loose, $item.Path)
    Assert ("panel ShowMember reads loose " + $item.Path) ($loosePreview.Status -eq 'ok' -and $loosePreview.Kind -eq $item.Kind -and $panel.RowCount -eq $item.Rows)
}
$missing = $panel.ShowMember((Join-Path $run 'missing.gp2'), 'shipMPos.bin')
Assert 'panel ShowMember names a missing archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing' -and $panel.RowCount -eq 0)
[IO.File]::WriteAllBytes((Join-Path $run 'fake.gp2'), [byte[]]@(1,2,3,4))
$missingMember = $panel.ShowMember((Join-Path $run 'fake.gp2'), 'shipMPos.bin')
Assert 'panel ShowMember names a missing member' ($missingMember.Status -eq 'refused' -and $missingMember.Reason -match 'member not found in fake.gp2: shipMPos.bin' -and $panel.RowCount -eq 0)

Write-Host ("Loose BIN preview checks passed: " + $script:passed)
exit 0
