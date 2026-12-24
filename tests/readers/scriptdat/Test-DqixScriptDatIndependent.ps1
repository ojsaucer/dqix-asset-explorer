# Independent Agent 4 review check for the script DAT param reader and panel.
# Read-only over the accepted workspace and canonical inventory; extracts param.pac
# with its own BTAF/BTNF reader, decodes every 24-byte row independently, and compares
# the full output with DqixScriptDatPreview and DqixScriptDatPreviewPanel.
# Writes only a temporary loose DAT and PNG under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-scriptdat-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
$expectedInventorySha = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Get-Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-U16([byte[]]$B, [int]$At) {
    return ([int]$B[$At] -bor ([int]$B[$At + 1] -shl 8))
}
function Get-U32([byte[]]$B, [int]$At) {
    return ([uint32]$B[$At] -bor ([uint32]$B[$At + 1] -shl 8) -bor ([uint32]$B[$At + 2] -shl 16) -bor ([uint32]$B[$At + 3] -shl 24))
}
function Find-Ascii([byte[]]$B, [string]$Text, [int]$Start) {
    for ($i = $Start; $i -le $B.Length - $Text.Length; $i++) {
        if ([Text.Encoding]::ASCII.GetString($B, $i, $Text.Length) -ceq $Text) { return $i }
    }
    return -1
}
function U32Str([uint32]$V) { return $V.ToString([Globalization.CultureInfo]::InvariantCulture) }
function IntStr([int]$V) { return $V.ToString([Globalization.CultureInfo]::InvariantCulture) }
function Get-DecodedTable([byte[]]$B) {
    $all = New-Object 'System.Collections.Generic.List[string[]]'
    $invalidBands = 0
    for ($level = 1; $level -le 99; $level++) {
        $at = 24 * ($level - 1)
        $maxHp = Get-U32 $B $at
        $maxMp = Get-U32 $B ($at + 4)
        $agility = Get-U16 $B ($at + 8)
        $attack = Get-U16 $B ($at + 10)
        $defense = Get-U16 $B ($at + 12)
        $band = [int]$B[$at + 14]
        $exp = Get-U32 $B ($at + 15)
        $gold = Get-U32 $B ($at + 19)
        $drop = [int]$B[$at + 23]
        if ($band -lt 1 -or $band -gt 3) { $invalidBands++ }
        $all.Add([string[]]@(
            'level', (IntStr $level), (U32Str $maxHp), (U32Str $maxMp),
            (IntStr $agility), (IntStr $attack), (IntStr $defense), (IntStr $band),
            (U32Str $exp), (U32Str $gold), (IntStr $drop), '', '', ''
        ))
    }
    $moveCount = [int]$B[2376]
    for ($i = 0; $i -lt $moveCount; $i++) {
        $at = 2377 + 4 * $i
        $moveId = Get-U16 $B $at
        $learnLevel = [int]$B[$at + 2]
        $announce = if ($B[$at + 3] -ne 0) { 'yes' } else { 'no' }
        $all.Add([string[]]@(
            'move', '', '', '', '', '', '', '', '', '', '',
            (IntStr $moveId), (IntStr $learnLevel), $announce
        ))
    }
    $nonzeroUnused = 0
    for ($i = $moveCount; $i -lt 10; $i++) {
        $at = 2377 + 4 * $i
        if ($B[$at] -ne 0 -or $B[$at + 1] -ne 0 -or $B[$at + 2] -ne 0 -or $B[$at + 3] -ne 0) { $nonzeroUnused++ }
    }
    return @{ MoveCount = $moveCount; Rows = $all; InvalidBands = $invalidBands; NonzeroUnused = $nonzeroUnused }
}
function Get-PanelControl([object]$Panel, [string]$Name) {
    foreach ($control in $Panel.Controls) {
        if ([string]$control.Name -eq $Name) { return $control }
    }
    return $null
}

Assert 'canonical inventory SHA-256 matches the audit document' ((Get-Sha256File $Inventory) -eq $expectedInventorySha)
Assert 'canonical inventory byte length is 71,842,366' ((Get-Item -LiteralPath $Inventory).Length -eq 71842366)

$expectedNames = @('p_500.dat', 'p_501.dat', 'p_502.dat', 'p_503.dat', 'p_504.dat', 'p_505.dat', 'p_506.dat', 'p_507.dat', 'p_508.dat', 'p_511.dat', 'p_512.dat', 'p_513.dat', 'p_514.dat')
$expectedMoves = @{
    'p_500.dat' = 4; 'p_501.dat' = 6; 'p_502.dat' = 4; 'p_503.dat' = 5; 'p_504.dat' = 8
    'p_505.dat' = 5; 'p_506.dat' = 7; 'p_507.dat' = 5; 'p_508.dat' = 6; 'p_511.dat' = 6
    'p_512.dat' = 6; 'p_513.dat' = 9; 'p_514.dat' = 6
}
$expectedColumns = @('kind', 'level', 'max_hp', 'max_mp', 'agility', 'attack', 'defense', 'alternate_version', 'reward_exp', 'reward_gold', 'drop_list_index', 'move_id', 'learn_level', 'announce_learn')

$datRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($line in [IO.File]::ReadLines($Inventory)) {
    if ($line.IndexOf('"ResourceCategory":"script"') -lt 0) { continue }
    if ($line.IndexOf('"SourceContainer":"data/data/tmap/param.pac"') -lt 0) { continue }
    $clean = $line.Trim()
    if ($clean.EndsWith(',')) { $clean = $clean.Substring(0, $clean.Length - 1) }
    $datRows.Add(($clean | ConvertFrom-Json))
}
Assert 'inventory lists 13 script DAT param rows' ($datRows.Count -eq 13)
$invByName = @{}
foreach ($row in $datRows) {
    $name = [string]$row.OriginalFilename
    Assert ("inventory lists $name once") (-not $invByName.ContainsKey($name))
    $invByName[$name] = $row
    Assert ("$name inventory category/format/status") ([string]$row.ResourceCategory -eq 'script' -and [string]$row.DetectedFormat -eq 'DAT' -and [string]$row.ParsingStatus -eq 'validated' -and [string]$row.ParseMessage -eq '')
    Assert ("$name inventory size and path") ([int]$row.Size -eq 2417 -and [string]$row.OriginalPath -eq ('data/data/tmap/param.pac!' + $name))
}
foreach ($name in $expectedNames) { Assert ("inventory has $name") ($invByName.ContainsKey($name)) }

# Independent NARC extraction from param.pac (BTAF FAT + BTNF names + GMIF payload).
$pacPath = Join-Path $unpacked 'data\data\tmap\param.pac'
Assert 'param.pac exists in the accepted workspace' (Test-Path -LiteralPath $pacPath -PathType Leaf)
[byte[]]$pac = [IO.File]::ReadAllBytes($pacPath)
Assert 'param.pac starts with NARC' ([Text.Encoding]::ASCII.GetString($pac, 0, 4) -eq 'NARC')
$bt = Find-Ascii $pac 'BTAF' 0
$btn = Find-Ascii $pac 'BTNF' $bt
$gm = Find-Ascii $pac 'GMIF' $btn
Assert 'param.pac has BTAF, BTNF and GMIF sections' ($bt -ge 0x10 -and $btn -gt $bt -and $gm -gt $btn)
$count = [int]([BitConverter]::ToUInt16($pac, $bt + 8))
Assert 'BTAF member count is 13' ($count -eq 13)
$nameArea = [Text.Encoding]::ASCII.GetString($pac, $btn, $gm - $btn)
$nameMatches = [regex]::Matches($nameArea, 'p_\d{3}\.dat')
$names = New-Object 'System.Collections.Generic.List[string]'
foreach ($m in $nameMatches) { $names.Add($m.Value) }
Assert 'BTNF names are the 13 expected members in order' ($names.Count -eq 13 -and (($names -join ',') -ceq ($expectedNames -join ',')))
$dataStart = $gm + 8
$rawByName = @{}
for ($i = 0; $i -lt $count; $i++) {
    $startPos = [int]([BitConverter]::ToUInt32($pac, $bt + 12 + 8 * $i))
    $endPos = [int]([BitConverter]::ToUInt32($pac, $bt + 12 + 8 * $i + 4))
    $len = $endPos - $startPos
    $raw = New-Object byte[] $len
    [Array]::Copy($pac, $dataStart + $startPos, $raw, 0, $len)
    $name = $names[$i]
    $rawByName[$name] = $raw
    Assert ("$name extracted from NARC is 2,417 bytes") ($len -eq 2417)
    Assert ("$name extracted bytes match inventory size and SHA-256") ($invByName.ContainsKey($name) -and $len -eq [int]$invByName[$name].Size -and (Get-Sha256Bytes $raw) -eq ([string]$invByName[$name].SHA256).ToLowerInvariant())
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if ($null -eq ('DqixScriptDatPreview' -as [type]) -or $null -eq ('DqixScriptDatPreviewPanel' -as [type])) {
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
}
if ($null -eq ('DqixScriptDatPreview' -as [type]) -or $null -eq ('DqixScriptDatPreviewPanel' -as [type])) {
    throw 'DqixScriptDatPreview and DqixScriptDatPreviewPanel are not compiled from the reviewed tree.'
}

$parsed = 0
$refused = 0
$totalRows = 0
$totalLevelRows = 0
$totalMoveRows = 0
$invalidBands = 0
$nonzeroUnused = 0
$cellComparisons = 0
$badColumns = 0
$badMetadata = 0
$badRows = 0
$badNotes = 0
$previews = @{}

foreach ($name in $expectedNames) {
    $raw = $rawByName[$name]
    $expected = Get-DecodedTable $raw
    $p = [DqixScriptDatPreview]::Read($raw, $name)
    Assert ("$name parses OK") ($p.Status -eq 'ok' -and $p.Reason -eq '' -and $p.Rows.Count -gt 0)
    if ([string]$p.Status -ne 'ok') { $refused++; continue }
    $parsed++
    $previews[$name] = $p
    $invalidBands += $expected.InvalidBands
    $nonzeroUnused += $expected.NonzeroUnused
    $wantMoves = [int]$expectedMoves[$name]
    $wantRows = 99 + $wantMoves
    Assert ("$name row counts and move count are 99 + $wantMoves = $wantRows") ($p.LevelRows -eq 99 -and $p.MoveRows -eq $wantMoves -and $p.MoveCount -eq $wantMoves -and $p.Records -eq $wantRows -and $p.Rows.Count -eq $wantRows -and $expected.MoveCount -eq $wantMoves -and $expected.Rows.Count -eq $wantRows)
    Assert ("$name source metadata matches raw bytes") ($p.Family -eq 'script-dat' -and $p.StoredLength -eq 2417 -and $p.DecodedLength -eq 2417 -and $p.SourceName -eq $name -and $p.SourceSHA256 -eq (Get-Sha256Bytes $raw))
    Assert ("$name layout names the 24-byte rows and fixed slots") ($p.Layout -match '99 x 24-byte level rows' -and $p.Layout -match '1-byte move count' -and $p.Layout -match '10 x 4-byte move slots')
    $headHex = ([BitConverter]::ToString($raw, 0, 4)).Replace('-', ' ')
    $headMaxHp = [uint32](Get-U32 $raw 0)
    $noteOk = ($p.Note -match 'a106274e8358f70e2f37ddad5edafc97205ac1cf' -and $p.Note -match 'b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7' -and $p.Note -match '49060dd7f1f44797264d44a157acfa60bfc13ab4' -and $p.Note -match 'LoadLegacyBossStats' -and $p.Note -match 'legacy_bosses' -and $p.Note -match 'sources disagree' -and $p.Note -match 'agility, attack, defense' -and $p.Note -match 'attack, defense, agility' -and $p.Note -match 'keeps the ZevyaDev/DQIX order' -and $p.Note -match ('head ' + [regex]::Escape($headHex) + ' is level-1 max_hp ' + (U32Str $headMaxHp) + ', not LZ10'))
    if (-not $noteOk) { $badNotes++ }
    $colsOk = ($p.Columns.Count -eq 14 -and $p.ColumnWidths.Count -eq 14)
    if ($colsOk) {
        for ($c = 0; $c -lt 14; $c++) {
            if ($p.Columns[$c] -cne $expectedColumns[$c] -or $p.ColumnWidths[$c] -le 0) { $colsOk = $false }
        }
    }
    if (-not $colsOk) { $badColumns++ }
    if ($p.Describe() -notmatch 'Script DAT param rows' -or $p.Describe() -notmatch '99 level') { $badMetadata++ }
    $rowMismatch = 0
    if ($p.Rows.Count -ne $expected.Rows.Count) { $rowMismatch++ } else {
        for ($r = 0; $r -lt $p.Rows.Count; $r++) {
            $got = $p.Rows[$r]
            $want = $expected.Rows[$r]
            if ($got.Length -ne 14) { $rowMismatch++; continue }
            for ($c = 0; $c -lt 14; $c++) {
                $cellComparisons++
                if ($got[$c] -cne $want[$c]) { $rowMismatch++ }
            }
        }
    }
    if ($rowMismatch -ne 0) { $badRows += $rowMismatch }
    $totalRows += $p.Rows.Count
    $totalLevelRows += $p.LevelRows
    $totalMoveRows += $p.MoveRows
}

Assert 'all 13 DAT rows parse and none are refused' ($parsed -eq 13 -and $refused -eq 0)
Assert 'all 1,364 preview rows and 14 cells per row match the independent raw decode' ($totalRows -eq 1364 -and $totalLevelRows -eq 1287 -and $totalMoveRows -eq 77 -and $cellComparisons -eq 1364 * 14 -and $badRows -eq 0)
Assert 'all 13 previews have the exact 14 columns and positive widths' ($badColumns -eq 0)
Assert 'all 13 previews carry the reference note and describe text' ($badNotes -eq 0 -and $badMetadata -eq 0)
Assert 'all 1,287 real level rows have alternate_version 1..3' ($invalidBands -eq 0)
Assert 'all unused move slots are zero' ($nonzeroUnused -eq 0)
Assert 'p_500 SHA-256 matches the recorded hash' ((Get-Sha256Bytes $rawByName['p_500.dat']) -eq '67942170475f8348f30204e4e240d9717ecacc8070b31f8c1ce024670ae1a549')
Assert 'p_500 raw head is 4C 1D 00 00 (max_hp 7500)' ($rawByName['p_500.dat'][0] -eq 0x4C -and $rawByName['p_500.dat'][1] -eq 0x1D -and $rawByName['p_500.dat'][2] -eq 0 -and $rawByName['p_500.dat'][3] -eq 0)
Assert 'p_502 raw head is 64 19 00 00 (max_hp 6500)' ($rawByName['p_502.dat'][0] -eq 0x64 -and $rawByName['p_502.dat'][1] -eq 0x19 -and $rawByName['p_502.dat'][2] -eq 0 -and $rawByName['p_502.dat'][3] -eq 0)

$p500 = $previews['p_500.dat']
$p502 = $previews['p_502.dat']
Assert 'p_502 Note uses its own head 64 19 00 00 and max_hp 6500, not the p_500 head' ($p502.Note -match 'head 64 19 00 00 is level-1 max_hp 6500, not LZ10' -and $p502.Note -notmatch '4C 1D 00 00' -and $p502.Note -match 'sources disagree' -and $p502.Note -match 'keeps the ZevyaDev/DQIX order' -and $p502.Rows[0][2] -eq '6500')
Assert 'p_500 level 1 reads 7500/255/190/640/450/band1/63600/2490/drop1' ($p500.Rows[0][1] -eq '1' -and $p500.Rows[0][2] -eq '7500' -and $p500.Rows[0][3] -eq '255' -and $p500.Rows[0][4] -eq '190' -and $p500.Rows[0][5] -eq '640' -and $p500.Rows[0][6] -eq '450' -and $p500.Rows[0][7] -eq '1' -and $p500.Rows[0][8] -eq '63600' -and $p500.Rows[0][9] -eq '2490' -and $p500.Rows[0][10] -eq '1')
Assert 'p_500 level 99 reads 15066/255/304/1286/675/band3/168637/6602/drop10' ($p500.Rows[98][1] -eq '99' -and $p500.Rows[98][2] -eq '15066' -and $p500.Rows[98][3] -eq '255' -and $p500.Rows[98][4] -eq '304' -and $p500.Rows[98][5] -eq '1286' -and $p500.Rows[98][6] -eq '675' -and $p500.Rows[98][7] -eq '3' -and $p500.Rows[98][8] -eq '168637' -and $p500.Rows[98][9] -eq '6602' -and $p500.Rows[98][10] -eq '10')
Assert 'p_500 four real move rows read 94/24, 266/33, 535/48, 189/57 with announce=yes' ($p500.Rows.Count -eq 103 -and $p500.Rows[99][0] -eq 'move' -and $p500.Rows[99][11] -eq '94' -and $p500.Rows[99][12] -eq '24' -and $p500.Rows[99][13] -eq 'yes' -and $p500.Rows[100][11] -eq '266' -and $p500.Rows[100][12] -eq '33' -and $p500.Rows[100][13] -eq 'yes' -and $p500.Rows[101][11] -eq '535' -and $p500.Rows[101][12] -eq '48' -and $p500.Rows[101][13] -eq 'yes' -and $p500.Rows[102][11] -eq '189' -and $p500.Rows[102][12] -eq '57' -and $p500.Rows[102][13] -eq 'yes')

# Named refusals: null, wrong lengths, a move count above the 10 fixed slots, and Refuse().
$p = [DqixScriptDatPreview]::Read($null, 'missing.dat')
Assert 'null bytes are refused with no rows or columns' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: no bytes.' -and $p.Rows.Count -eq 0 -and $p.Columns.Count -eq 0 -and $p.LevelRows -eq 0 -and $p.MoveRows -eq 0)
[byte[]]$short = New-Object byte[] 2416
[byte[]]$long = New-Object byte[] 2418
$p = [DqixScriptDatPreview]::Read($short, 'short.dat')
Assert '2,416-byte input is refused by length' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: param DAT length 2416 is not 2417.' -and $p.Rows.Count -eq 0)
$p = [DqixScriptDatPreview]::Read($long, 'long.dat')
Assert '2,418-byte input is refused by length' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: param DAT length 2418 is not 2417.' -and $p.Rows.Count -eq 0)
[byte[]]$tooMany = [byte[]]$rawByName['p_500.dat'].Clone()
$tooMany[2376] = 11
$p = [DqixScriptDatPreview]::Read($tooMany, 'moves11.dat')
Assert 'move count 11 is refused above the 10 fixed slots' ($p.Status -eq 'refused' -and $p.Reason -eq 'refused: level-up move count 11 is above 10.' -and $p.Rows.Count -eq 0)
$p = [DqixScriptDatPreview]::Refuse('x.dat', 'refused: test')
Assert 'Refuse keeps its name, reason and refusal description' ($p.Status -eq 'refused' -and $p.SourceName -eq 'x.dat' -and $p.Reason -eq 'refused: test' -and $p.Describe() -eq 'Script DAT refused: refused: test')

# Headless panel over the real param.pac and all 13 real members.
$panel = New-Object DqixScriptDatPreviewPanel
Assert 'RequiredControls lists the panel controls' (([DqixScriptDatPreviewPanel]::RequiredControls -join ',') -ceq 'ScriptDatPreviewGrid,ScriptDatPreviewSummary,ScriptDatPreviewStatus,ScriptDatExportCsv,ScriptDatExportJson')
$report = $panel.ControlReport()
Assert 'ControlReport names controls and methods' ($report -match 'ScriptDatPreviewGrid' -and $report -match 'ScriptDatPreviewSummary' -and $report -match 'ScriptDatPreviewStatus' -and $report -match 'DqixScriptDatPreview\.Read')
Assert 'MissingControls is empty for the live panel' ([DqixScriptDatPreviewPanel]::MissingControls($report).Count -eq 0)
Assert 'MissingControls lists all three for an empty report' ([DqixScriptDatPreviewPanel]::MissingControls('').Count -eq 3)
$grid = Get-PanelControl $panel 'ScriptDatPreviewGrid'
Assert 'panel has the grid, summary and status controls' ($null -ne $grid -and $null -ne (Get-PanelControl $panel 'ScriptDatPreviewSummary') -and $null -ne (Get-PanelControl $panel 'ScriptDatPreviewStatus'))

$panelRowsOk = 0
foreach ($name in $expectedNames) {
    $wantRows = 99 + [int]$expectedMoves[$name]
    $shown = $panel.ShowMember($pacPath, $name)
    if ($shown.Status -eq 'ok' -and $panel.RowCount -eq $wantRows -and $shown.Records -eq $wantRows -and $shown.LevelRows -eq 99 -and $shown.MoveCount -eq [int]$expectedMoves[$name] -and $shown.SourceSHA256 -eq (Get-Sha256Bytes $rawByName[$name])) { $panelRowsOk++ }
}
Assert 'ShowMember(param.pac, name) parses all 13 real members with exact row counts' ($panelRowsOk -eq 13)
$prefixShown = $panel.ShowMember($pacPath, 'param.pac!p_500.dat')
Assert 'ShowMember accepts the param.pac!p_500.dat member path form' ($prefixShown.Status -eq 'ok' -and $panel.RowCount -eq 103 -and $grid.Columns.Count -eq 14 -and $grid.Items[0].Text -eq 'level' -and $grid.Items[0].SubItems[2].Text -eq '7500' -and $grid.Items[98].SubItems[2].Text -eq '15066' -and $grid.Items[102].SubItems[13].Text -eq 'yes')

$loose = Join-Path $run 'p_500.dat'
[IO.File]::WriteAllBytes($loose, $rawByName['p_500.dat'])
$looseShown = $panel.ShowMember($loose, 'p_500.dat')
Assert 'ShowMember reads a loose p_500.dat with the same 103 rows' ($looseShown.Status -eq 'ok' -and $panel.RowCount -eq 103 -and $looseShown.SourceSHA256 -eq $p500.SourceSHA256)
$directShown = $panel.ShowDat($rawByName['p_500.dat'], 'p_500.dat')
Assert 'ShowDat reads raw p_500 bytes with the same 103 rows' ($directShown.Status -eq 'ok' -and $panel.RowCount -eq 103 -and $directShown.Rows[98][2] -eq '15066')

$bmp = $directShown.RenderTableBitmap(960, 540, 103)
Assert 'RenderTableBitmap renders the real p_500 at 960x540' ($null -ne $bmp -and $bmp.Width -eq 960 -and $bmp.Height -eq 540)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 960, 540)
$pngPath = [string]$export.PngPath
Assert 'ExportDisplayed writes a non-empty PNG under the test root' ((Test-Path -LiteralPath $pngPath -PathType Leaf) -and ([IO.FileInfo]$pngPath).FullName.StartsWith($run, [StringComparison]::OrdinalIgnoreCase) -and ((Get-Item -LiteralPath $pngPath).Length -gt 1000))
[byte[]]$pngHead = [IO.File]::ReadAllBytes($pngPath)
Assert 'exported PNG has the PNG signature and recorded SHA-256' ($pngHead.Length -ge 8 -and $pngHead[0] -eq 0x89 -and $pngHead[1] -eq 0x50 -and $pngHead[2] -eq 0x4E -and $pngHead[3] -eq 0x47 -and [string]$export.PngSHA256 -eq (Get-Sha256File $pngPath))

$refusedShown = $panel.ShowDat($short, 'short.dat')
$gridAfterRefusal = Get-PanelControl $panel 'ScriptDatPreviewGrid'
Assert 'panel refusal clears rows, columns and status text' ($refusedShown.Status -eq 'refused' -and $panel.RowCount -eq 0 -and $gridAfterRefusal.Columns.Count -eq 0 -and $refusedShown.Reason -eq 'refused: param DAT length 2416 is not 2417.')
$missingMember = $panel.ShowMember($pacPath, 'p_509.dat')
Assert 'ShowMember names a missing member and clears rows' ($missingMember.Status -eq 'refused' -and $missingMember.Reason -eq 'member not found in param.pac: p_509.dat' -and $panel.RowCount -eq 0)
$missingArchive = $panel.ShowMember((Join-Path $run 'missing.pac'), 'p_500.dat')
Assert 'ShowMember names a missing archive' ($missingArchive.Status -eq 'refused' -and $missingArchive.Reason -match '^archive is missing: ')

Write-Host ("Script DAT independent checks passed: " + $script:passed)
Write-Host ("Script DAT totals: " + $parsed + " parsed, " + $refused + " refused, " + $totalRows + " rows (" + $totalLevelRows + " level + " + $totalMoveRows + " move), " + $cellComparisons + " cells compared")
Write-Host ("Script DAT panel PNG SHA-256: " + [string]$export.PngSHA256)
exit 0
