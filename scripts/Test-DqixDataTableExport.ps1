# Synthetic checks for the NAT data-table CSV and JSON export. No ROM or workspace is read.
# Covers the parsed layouts used by the open data-table rows (equipment, tools, mon_data,
# mon_list, mon_btldata), the named refusals, the panel buttons and the existing PNG export.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-datatable-export-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ($null -eq ('DqixNatPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }
Add-Type -AssemblyName Microsoft.VisualBasic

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
function Put32([byte[]]$b, [int]$at, [long]$v) {
    [uint32]$u = [uint32]($v -band 0xFFFFFFFF)
    $b[$at] = [byte]($u -band 0xFF)
    $b[$at + 1] = [byte](($u -shr 8) -band 0xFF)
    $b[$at + 2] = [byte](($u -shr 16) -band 0xFF)
    $b[$at + 3] = [byte](($u -shr 24) -band 0xFF)
}
function PutText([byte[]]$b, [int]$at, [string]$Text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
    [Array]::Copy($bytes, 0, $b, $at, $bytes.Length)
    return $bytes.Length
}
function Read-CsvFields([string]$Path) {
    $parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($Path)
    $parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
    $parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
    $list = New-Object 'System.Collections.Generic.List[string[]]'
    try { while (!$parser.EndOfData) { $fields = $parser.ReadFields(); if ($null -ne $fields) { $list.Add($fields) } } }
    finally { $parser.Close() }
    return ,$list
}
function Expect-ExportRefused([DqixNatPreview]$Preview, [string]$Label) {
    $threw = $false
    try { [void]$Preview.ToCsv() } catch [IO.InvalidDataException] { $threw = $true }
    Assert ($Label + ' CSV refused') $threw
    $threw = $false
    try { [void]$Preview.ToJson() } catch [IO.InvalidDataException] { $threw = $true }
    Assert ($Label + ' JSON refused') $threw
    $threw = $false
    try { [void]$Preview.ExportCsvTo((Join-Path $run ($Label + '-refused.csv'))) } catch [IO.InvalidDataException] { $threw = $true }
    Assert ($Label + ' file export refused') ($threw -and !(Test-Path -LiteralPath (Join-Path $run ($Label + '-refused.csv'))))
}

# --- equipment layout: N=2, item records at 0x10, stats records at 0x10+32N, names at 64N+100.
$equipNames = [Text.Encoding]::ASCII.GetBytes("alpha`0beta`0")
$equipAt = 64 * 2 + 100
[byte[]]$equip = New-Buffer ($equipAt + $equipNames.Length)
Put32 $equip 0 2
Put32 $equip 8 $equipNames.Length
Put32 $equip (16 + 8) (5 -shl 12)
Put16 $equip (16 + 0x14) 12170
Put32 $equip (48 + 8) (6 -shl 12)
Put16 $equip (48 + 0x14) 12171
$statsAt = 16 + 32 * 2
Put16 $equip $statsAt 1
Put32 $equip ($statsAt + 4) (7 -bor (3 -shl 10))
Put32 $equip ($statsAt + 8) 5
Put32 $equip ($statsAt + 16) (11 -bor (3 -shl 10) -bor (5 -shl 20))
Put16 $equip ($statsAt + 32) 2
Put32 $equip ($statsAt + 36) (9 -bor (4 -shl 10))
Put32 $equip ($statsAt + 40) 6
[Array]::Copy($equipNames, 0, $equip, $equipAt, $equipNames.Length)
$p = [DqixNatPreview]::Read($equip, 'itemdt_a_de.nat')
Assert 'equipment parses two rows' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 2 -and $p.Columns.Count -eq 21)
$csvPath = Join-Path $run 'itemdt_a_de.csv'
$jsonPath = Join-Path $run 'itemdt_a_de.json'
$written = [DqixNatPreview]::Read($equip, 'itemdt_a_de.nat').ExportCsvTo($csvPath)
Assert 'equipment CSV file written' ($written -eq $csvPath -and (Test-Path -LiteralPath $csvPath) -and ((Get-Item -LiteralPath $csvPath).Length -gt 0))
$bytes = [IO.File]::ReadAllBytes($csvPath)
Assert 'equipment CSV has no UTF-8 BOM' (!($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF))
$fields = Read-CsvFields $csvPath
Assert 'equipment CSV has header plus two rows' ($fields.Count -eq 3)
Assert 'equipment CSV header is the panel columns' ($fields[0].Length -eq 21 -and $fields[0][0] -eq 'entry_index' -and $fields[0][1] -eq 'item_id' -and $fields[0][12] -eq 'vocations_mask')
Assert 'equipment CSV row values match the reader' ($fields[1].Length -eq 21 -and $fields[1][1] -eq '12170' -and $fields[2][1] -eq '12171' -and $fields[1][3] -eq '7' -and $fields[1][9] -eq '11' -and $fields[1][10] -eq '3')
$written = $p.ExportJsonTo($jsonPath)
$obj = Get-Content -LiteralPath $written -Raw -Encoding UTF8 | ConvertFrom-Json
Assert 'equipment JSON parses with schema fields' ($obj.Schema -eq 'dqix-nat-data-table-v1' -and $obj.Family -eq 'itemdt_a' -and $obj.Rows.Count -eq 2 -and $obj.Columns.Count -eq 21)
Assert 'equipment JSON values match the reader' ($obj.Rows[0].item_id -eq '12170' -and $obj.Rows[1].item_id -eq '12171' -and $obj.SourceSHA256 -eq $p.SourceSHA256)
$threw = $false
try { [void]$p.ExportCsvTo($csvPath) } catch [IO.IOException] { $threw = $true }
Assert 'equipment CSV export refuses an existing file' $threw

# --- equipment names count mismatch: the itemdt_b_es refusal rule.
$badNames = [Text.Encoding]::ASCII.GetBytes("one`0two`0")
$badAt = 64 * 1 + 100
[byte[]]$equipBad = New-Buffer ($badAt + $badNames.Length)
Put32 $equipBad 0 1
Put32 $equipBad 8 $badNames.Length
Put32 $equipBad (16 + 8) (5 -shl 12)
Put16 $equipBad (16 + 0x14) 12170
Put16 $equipBad (16 + 32) 1
Put32 $equipBad (16 + 32 + 4) 7
[Array]::Copy($badNames, 0, $equipBad, $badAt, $badNames.Length)
$p = [DqixNatPreview]::Read($equipBad, 'itemdt_b_es.nat')
Assert 'itemdt_b_es names mismatch stays refused' ($p.Status -eq 'refused' -and $p.Reason -match 'holds 2 names for 1 entries')
Expect-ExportRefused $p 'itemdt_b_es'

# --- tools layout: N=1, records at 32, names at 32N+100.
[byte[]]$tools = New-Buffer 137
Put16 $tools 0 1
Put32 $tools 8 5
Put16 $tools 36 22000
Put16 $tools 38 4
Put16 $tools 40 65535
[void](PutText $tools 132 "herb`0")
$p = [DqixNatPreview]::Read($tools, 'itemdt_t_fr.nat')
Assert 'tools parses one row' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Columns.Count -eq 12)
$toolsCsv = Join-Path $run 'itemdt_t_fr.csv'
[void]$p.ExportCsvTo($toolsCsv)
$fields = Read-CsvFields $toolsCsv
Assert 'tools CSV header and row' ($fields.Count -eq 2 -and $fields[0][1] -eq 'item_id' -and $fields[0][2] -eq 'price_word' -and $fields[1][1] -eq '22000' -and $fields[1][3] -eq '65535')

# --- mon_data layout: count=1, 28-byte record, strings with a comma and a quote in the name.
$monName = 'slime, "king"'
$monPlural = 'slimes'
$monCode = 'z000a'
$nameLen = [Text.Encoding]::UTF8.GetByteCount($monName)
$pluralLen = [Text.Encoding]::UTF8.GetByteCount($monPlural)
$codeLen = [Text.Encoding]::UTF8.GetByteCount($monCode)
$strings = $monName + [char]0 + $monCode + [char]0 + $monPlural + [char]0
$stringBytes = [Text.Encoding]::UTF8.GetByteCount($strings)
[byte[]]$monData = New-Buffer (4 + 28 + $stringBytes)
Put32 $monData 0 (1 -bor ($stringBytes -shl 12))
Put32 $monData (4 + 0) 0
Put32 $monData (4 + 4) ($nameLen + 1)
Put32 $monData (4 + 0x14) ($nameLen + 1 + $codeLen + 1)
Put16 $monData (4 + 8) 7
Put16 $monData (4 + 0x0A) (3 -bor (2 -shl 7))
Put16 $monData (4 + 0x10) 5
[void](PutText $monData 32 $strings)
$p = [DqixNatPreview]::Read($monData, 'mon_data_en.nat')
Assert 'mon_data parses one row' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Columns.Count -eq 14 -and $p.Rows[0][3] -eq $monName)
$monCsv = Join-Path $run 'mon_data_en.csv'
$monJson = Join-Path $run 'mon_data_en.json'
[void]$p.ExportCsvTo($monCsv)
$fields = Read-CsvFields $monCsv
Assert 'mon_data CSV quotes the comma and quote name' ($fields.Count -eq 2 -and $fields[0].Length -eq 14 -and $fields[0][3] -eq 'name' -and $fields[1].Length -eq 14 -and $fields[1][3] -eq $monName -and $fields[1][5] -eq $monCode)
$csvText = [IO.File]::ReadAllText($monCsv)
Assert 'mon_data CSV uses RFC 4180 quoting' ($csvText.Contains('"slime, ""king"""'))
[void]$p.ExportJsonTo($monJson)
$obj = Get-Content -LiteralPath $monJson -Raw -Encoding UTF8 | ConvertFrom-Json
Assert 'mon_data JSON escapes the name and keeps columns' ($obj.Family -eq 'mon_data' -and $obj.Rows.Count -eq 1 -and $obj.Rows[0].name -eq $monName -and $obj.Rows[0].code -eq $monCode -and $obj.Columns.Count -eq 14)

# --- mon_list layout: count=1, 32-byte record, strings at 36.
$listStrings = 'z000a' + [char]0 + 'slime' + [char]0
$listBytes = [Text.Encoding]::UTF8.GetByteCount($listStrings)
[byte[]]$monList = New-Buffer (4 + 32 + $listBytes)
Put32 $monList 0 (1 -bor ($listBytes -shl 12))
Put32 $monList (4 + 4) 0
Put32 $monList (4 + 8) 6
Put16 $monList (4 + 0x0C) 1
[void](PutText $monList 36 $listStrings)
$p = [DqixNatPreview]::Read($monList, 'mon_list_fr.nat')
Assert 'mon_list parses one row' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Columns.Count -eq 4 -and $p.Rows[0][2] -eq 'slime')
$listCsv = Join-Path $run 'mon_list_fr.csv'
[void]$p.ExportCsvTo($listCsv)
$fields = Read-CsvFields $listCsv
Assert 'mon_list CSV header and row' ($fields.Count -eq 2 -and $fields[0][1] -eq 'bestiary_number' -and $fields[1][1] -eq '1' -and $fields[1][2] -eq 'slime')

# --- mon_btldata layout: head 0x1001 masks to one 132-byte record.
[byte[]]$btl = New-Buffer (4 + 132)
Put32 $btl 0 0x1001
Put16 $btl 4 42
Put16 $btl (4 + 0x5C) 99
$p = [DqixNatPreview]::Read($btl, 'mon_btldata.nat')
Assert 'mon_btldata parses one row' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Columns.Count -eq 14 -and $p.Rows[0][1] -eq '42' -and $p.Rows[0][8] -eq '99')
$btlCsv = Join-Path $run 'mon_btldata.csv'
$btlJson = Join-Path $run 'mon_btldata.json'
[void]$p.ExportCsvTo($btlCsv)
[void]$p.ExportJsonTo($btlJson)
$fields = Read-CsvFields $btlCsv
Assert 'mon_btldata CSV header and row' ($fields.Count -eq 2 -and $fields[0].Length -eq 14 -and $fields[0][1] -eq 'monster_number' -and $fields[1][1] -eq '42')
$obj = Get-Content -LiteralPath $btlJson -Raw -Encoding UTF8 | ConvertFrom-Json
Assert 'mon_btldata JSON parses' ($obj.Family -eq 'mon_btldata' -and $obj.Rows.Count -eq 1 -and $obj.Rows[0].monster_number -eq '42')

# --- every refused open family keeps its exact refusal and writes no table file.
[byte[]]$tiny = New-Buffer 4
foreach ($case in @(
    @{ Name = 'itemdt_en.nat'; Pattern = 'combined itemdt layout not proved' },
    @{ Name = 'itemdt_def.nat'; Pattern = 'itemdt_def layout raw' },
    @{ Name = 'enchab_en.nat'; Pattern = 'head count/text-size split does not apply' },
    @{ Name = 'mons_info2.nat'; Pattern = 'text starts 32,301' },
    @{ Name = 'verinfo.nat'; Pattern = 'count 27/text size 0' })) {
    $p = [DqixNatPreview]::Read($tiny, $case.Name)
    Assert ("refusal " + $case.Name) ($p.Status -eq 'refused' -and $p.Reason -match $case.Pattern)
    Expect-ExportRefused $p 'refusal-' + $case.Name
}

# --- panel: buttons appear, enable for parsed rows, stay off for refusals, write files.
$panel = New-Object DqixNatPreviewPanel
$report = $panel.ControlReport()
Assert 'panel control report lists the export buttons' ($report -match 'NatExportCsv' -and $report -match 'NatExportJson')
Assert 'panel missing controls is empty' ([DqixNatPreviewPanel]::MissingControls($report).Count -eq 0)
$csvButton = $panel.Controls.Find('NatExportCsv', $true)
$jsonButton = $panel.Controls.Find('NatExportJson', $true)
Assert 'panel has both export buttons' ($csvButton.Length -eq 1 -and $jsonButton.Length -eq 1 -and !$csvButton[0].Enabled -and !$jsonButton[0].Enabled)
$shown = $panel.ShowNat($monData, 'mon_data_en.nat')
Assert 'panel shows the parsed table and enables export' ($shown.Status -eq 'ok' -and $csvButton[0].Enabled -and $jsonButton[0].Enabled)
$panelCsv = Join-Path $run 'panel-mon_data.csv'
$panelJson = Join-Path $run 'panel-mon_data.json'
Assert 'panel CSV export writes' ($panel.ExportCsvTo($panelCsv) -eq $panelCsv -and (Test-Path -LiteralPath $panelCsv))
Assert 'panel JSON export writes' ($panel.ExportJsonTo($panelJson) -eq $panelJson -and (Test-Path -LiteralPath $panelJson))
$fields = Read-CsvFields $panelCsv
Assert 'panel CSV matches the reader rows' ($fields.Count -eq 2 -and $fields[1][3] -eq $monName)
$refused = $panel.ShowNat($tiny, 'enchab_en.nat')
Assert 'panel keeps the refusal and disables export' ($refused.Status -eq 'refused' -and !$csvButton[0].Enabled -and !$jsonButton[0].Enabled)
$threw = $false
try { [void]$panel.ExportCsvTo((Join-Path $run 'panel-refused.csv')) } catch [IO.InvalidDataException] { $threw = $true }
Assert 'panel refuses CSV export of a refused table' $threw

# --- the existing rendered PNG export still works.
$shown = $panel.ShowNat($monData, 'mon_data_en.nat')
$png = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'existing PNG table export still writes' ((Test-Path -LiteralPath $png.PngPath) -and (![string]::IsNullOrEmpty($png.PngSHA256)))
$panel.Dispose()

Write-Host ("Data-table export checks passed: " + $script:passed)
exit 0
