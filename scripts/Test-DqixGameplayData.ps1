<#
.SYNOPSIS
Checks that gameplay data is read as typed records and exported as CSV and JSON that read back the same.
.DESCRIPTION
Rom-free test. It builds two script tables from bytes: one with a string parameter that resolves and a
string parameter whose offset falls outside the data section, and one with no instruction walk at all.
It then checks the typed values, that an unproved meaning is named unknown and typed raw, the fixed
field order of the CSV header and the JSON schema, the field-by-field read-back, the byte-identical
JSON rebuilt from the CSV, and the refusals: a foreign CSV header and an export into an existing folder.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\gameplay-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixGameplayData' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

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

# A script table from bytes: 0x10 header, instructions from 0x10, then the string block.
function New-Table([string]$Path, [byte[]]$Blob, [int]$DeclaredStrings, [object[]]$Instructions) {
    $body = [Collections.Generic.List[byte]]::new()
    foreach ($i in $Instructions) {
        $body.Add([byte]($i.Opcode -band 0xFF)); $body.Add([byte](($i.Opcode -shr 8) -band 0xFF))
        $body.Add([byte]$i.Params)
        $typeBytes = [int][Math]::Ceiling((2 * $i.Params) / 8.0)
        for ($t = 0; $t -lt $typeBytes; $t++) { $body.Add([byte]0) }
        $total = $typeBytes + 3
        $paramsAt = $total + ((4 - ($total % 4)) % 4)
        while ($body.Count -lt $paramsAt) { $body.Add([byte]0) }
        foreach ($p in $i.Parameters) {
            $b = [BitConverter]::GetBytes([int]$p); foreach ($x in $b) { $body.Add($x) }
        }
        $extra = $paramsAt + 4 * $i.Params
        $pad = ((4 - ($extra % 4)) % 4)
        for ($t = 0; $t -lt $pad; $t++) { $body.Add([byte]0) }
    }
    while ($body.Count % 4 -ne 0) { $body.Add([byte]0) }
    $blobAt = 0x10 + $body.Count
    $bytes = [Collections.Generic.List[byte]]::new()
    $bytes.AddRange([BitConverter]::GetBytes([int]$Instructions.Count))
    $bytes.AddRange([BitConverter]::GetBytes([int]$blobAt))
    $bytes.AddRange([BitConverter]::GetBytes([int]$Blob.Length))
    $bytes.AddRange([BitConverter]::GetBytes([int]$DeclaredStrings))
    $bytes.AddRange($body); $bytes.AddRange($Blob)
    [IO.File]::WriteAllBytes($Path, $bytes.ToArray())
}

$resolved = New-Table (Join-Path $run 'str_probe.bin') ([Text.Encoding]::ASCII.GetBytes("Yes`0")) 1 @(
    @{ Opcode = 0x65; Params = 1; Parameters = @(0) },
    @{ Opcode = 0x64; Params = 1; Parameters = @(0x7FFFFF) })
$table = [DqixTextTable]::Read([IO.File]::ReadAllBytes((Join-Path $run 'str_probe.bin')), 'str_probe.bin')
$rows = [DqixGameplayData]::FromTable($table, 'probe/str_probe.bin')

Assert 'two string parameters, two typed rows' ($rows.Count -eq 2)
Assert 'row 0 names its table' ($rows[0].Table -eq 'probe/str_probe.bin')
Assert 'row 0 instruction is an int' ($rows[0].Instruction -eq 0)
Assert 'row 0 opcode is an int' ($rows[0].Opcode -eq 0x65)
Assert 'row 0 parameter is an int' ($rows[0].Parameter -eq 0)
Assert 'row 0 byte offset is an int' ($rows[0].ByteOffset -eq 0)
Assert 'row 0 string index is an int' ($rows[0].StringIndex -eq 0)
Assert 'row 0 text is the proven string' ($rows[0].Text -eq 'Yes')
Assert 'row 0 encoding is ASCII' ($rows[0].TextEncoding -eq 'ASCII')
Assert 'row 0 meaning names the proved rule' ($rows[0].ParameterMeaning -eq [DqixGameplayData]::MeaningProved)
Assert 'row 1 opcode is its own' ($rows[1].Opcode -eq 0x64)
Assert 'row 1 offset outside the block stays typed' ($rows[1].ByteOffset -eq 0x7FFFFF)
Assert 'row 1 meaning is unknown, not guessed' ($rows[1].ParameterMeaning -eq [DqixGameplayData]::MeaningUnknown)
Assert 'row 1 text is empty, not invented' ($rows[1].Text -eq '')
Assert 'row 1 encoding is raw' ($rows[1].TextEncoding -eq 'raw')

# A table with no string parameters has no instruction walk to type, so every string is raw and unknown.
# Two instructions with no parameters: the table is long enough to read and has no string parameter
# to walk, so the panel and the export fall back to file order with every meaning unknown.
$noWalk = New-Table (Join-Path $run 'str_nowalk.bin') ([Text.Encoding]::ASCII.GetBytes("Raw`0Yes`0")) 2 @(
    @{ Opcode = 0x01; Params = 0; Parameters = @() },
    @{ Opcode = 0x02; Params = 0; Parameters = @() })
$noWalkTable = [DqixTextTable]::Read([IO.File]::ReadAllBytes((Join-Path $run 'str_nowalk.bin')), 'str_nowalk.bin')
$noWalkRows = [DqixGameplayData]::FromTable($noWalkTable, 'probe/str_nowalk.bin')
Assert 'a table with no walk still lists its strings' ($noWalkRows.Count -eq $noWalkTable.Strings.Count)
Assert 'its rows carry no instruction' ($noWalkRows[0].Instruction -eq -1)
Assert 'its meaning is unknown' ($noWalkRows[0].ParameterMeaning -eq [DqixGameplayData]::MeaningUnknown)

# Fixed field order, in the CSV header and in the JSON schema.
$csv = [DqixGameplayData]::ToCsv($rows)
$lines = $csv -split "`r`n"
Assert 'the CSV header is the fixed field order' ($lines[0] -eq ([string]::Join(',', [DqixGameplayData]::Fields)))
Assert 'the CSV has one line per row plus the header' (($lines | Where-Object { $_.Length -gt 0 }).Count -eq 3)
Assert 'the header starts with Table and ends with Evidence' ($lines[0].StartsWith('Table,') -and $lines[0].EndsWith(',Evidence'))
$json = [DqixGameplayData]::ToJson($rows)
Assert 'the JSON names its schema' ($json.Contains('"Schema":"' + [DqixGameplayData]::Schema + '"'))
Assert 'the JSON carries field notes' ($json.Contains('"SchemaNote":') -and $json.Contains('"Fields":['))
Assert 'the JSON has one field entry per field' (([regex]::Matches($json, '"Type":"')).Count -eq [DqixGameplayData]::Fields.Length)
Assert 'the JSON has one row object per row' (([regex]::Matches($json, '"Text":"')).Count -eq 2)

# Round trip: read the CSV back and compare every field.
$readBack = [DqixGameplayData]::ReadCsv($csv)
Assert 'the CSV reads back as typed rows' ($readBack.Count -eq 2)
Assert 'every field compares equal' ($null -eq [DqixGameplayData]::Compare($rows, $readBack))
Assert 'the JSON rebuilt from the CSV is identical' ([DqixGameplayData]::ToJson($readBack) -eq $json)
$mutated = [DqixGameplayData]::ReadCsv($csv)
$mutated[1].Text = 'guessed'
Assert 'a changed field is reported by row and field' ([DqixGameplayData]::Compare($rows, $mutated) -match 'row 1 field Text')

# Refusals: a foreign header, and an export into a folder that already holds something.
Refused 'a foreign CSV header is refused' { [DqixGameplayData]::ReadCsv("Table,Text`r`nprobe,Yes`r`n") } 'fixed field order'
$export = Join-Path $run 'export'
$report = [DqixGameplayData]::Export($rows, $export, 'gameplay')
Assert 'the export reports the read-back comparison' ($report -match 'identical field by field')
Assert 'the CSV file is written' (Test-Path -LiteralPath (Join-Path $export 'gameplay.csv'))
Assert 'the JSON file is written' (Test-Path -LiteralPath (Join-Path $export 'gameplay.json'))
Assert 'the schema note is written' (Test-Path -LiteralPath (Join-Path $export 'gameplay.schema.md'))
$note = [IO.File]::ReadAllText((Join-Path $export 'gameplay.schema.md'))
Assert 'the schema note lists every field' ((($note -split "`n") | Where-Object { $_ -match '^\| ' }).Count -eq [DqixGameplayData]::Fields.Length)
Assert 'the schema note says unknown is not guessed' ($note -match 'unknown and typed raw')
Refused 'an export into an existing folder is refused' { [DqixGameplayData]::Export($rows, $export, 'gameplay') }

# Grid export follows the family filter and the search box, so the CSV holds only the rows on screen.
$grid = [DqixGameplayGrid]::new()
$hostForm = New-Object Windows.Forms.Form
try {
    $hostForm.Controls.Add($grid)
    $null = $hostForm.Handle
    $loaded = New-Object 'System.Collections.Generic.List[DqixGameplayRow]'
    foreach ($row in $rows) { $loaded.Add($row) }
    foreach ($row in $noWalkRows) { $loaded.Add($row) }
    $grid.ShowRows($loaded, 0)
    Assert 'the grid shows every loaded row with no filter' ($grid.RowCount -eq $loaded.Count -and $grid.ShownRows().Count -eq $loaded.Count)
    $familyBox = $grid.Controls.Find('GameplayFamily', $true)[0]
    $familyBox.SelectedItem = 'probe/str_nowalk.bin'
    Assert 'the family filter limits the shown rows' ($grid.RowCount -eq $noWalkRows.Count -and $grid.ShownRows().Count -eq $noWalkRows.Count)
    $searchBox = $grid.Controls.Find('GameplaySearch', $true)[0]
    $searchBox.Text = 'Raw'
    Assert 'the search box limits the shown rows further' ($grid.ShownRows().Count -eq 1 -and $grid.ShownRows()[0].Text -eq 'Raw')
    $gridOut = Join-Path $run 'grid-export'
    $grid.ExportAsync($gridOut, 'filtered')
    $gridWatch = [Diagnostics.Stopwatch]::StartNew()
    while ($grid.Worker.IsBusy -and $gridWatch.ElapsedMilliseconds -lt 10000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
    Assert 'the grid export finishes without a worker failure' (-not $grid.Worker.IsBusy -and $null -eq $grid.Worker.Failure)
    $gridLines = @([IO.File]::ReadAllLines((Join-Path $gridOut 'filtered.csv')) | Where-Object { $_.Length -gt 0 })
    Assert 'the grid export writes only the filtered row plus its header' ($gridLines.Count -eq 2 -and $gridLines[1] -match ',Raw,' -and $gridLines[1] -notmatch 'probe/str_probe\.bin')
    Refused 'a grid export with no shown rows is refused before the worker starts' {
        $searchBox.Text = 'no-row-matches-this'
        $grid.ExportAsync((Join-Path $run 'grid-empty'), 'none')
    } 'No gameplay rows are shown'

    # Regression: grid export follows the active column sort shown in the grid, not the raw filter order.
    $familyBox.SelectedIndex = 0
    $searchBox.Text = ''
    $grid.ShowRows($loaded, 0)
    $grid.ApplySort(8)
    $gridSortOut = Join-Path $run 'grid-sort-export'
    $grid.ExportAsync($gridSortOut, 'sorted')
    $gridSortWatch = [Diagnostics.Stopwatch]::StartNew()
    while ($grid.Worker.IsBusy -and $gridSortWatch.ElapsedMilliseconds -lt 10000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
    $sortedRead = [DqixGameplayData]::ReadCsv([IO.File]::ReadAllText((Join-Path $gridSortOut 'sorted.csv')))
    $sortedTexts = @($sortedRead | ForEach-Object { $_.Text })
    Assert ("grid export order matches the displayed Text sort (" + ($sortedTexts -join '|') + ")") (($sortedTexts -join '|') -eq '|Raw|Yes|Yes')
    $grid.ApplySort(8)

    # WAC-09 regression: a 20,000-row table must be shown at once on the UI thread. The grid is
    # virtual, so a reload after the member index lands, a family filter change and a column sort
    # stay well below a freeze instead of adding 20,000 control rows one by one.
    $bulk = [DqixGameplayRow]::new()
    $bulk.Table = 'bulk/table.bin'; $bulk.Instruction = 7; $bulk.Opcode = 0x65; $bulk.Parameter = 0
    $bulk.ParameterMeaning = [DqixGameplayData]::MeaningUnknown; $bulk.ByteOffset = 12
    $bulk.StringIndex = 3; $bulk.TextEncoding = 'ASCII'; $bulk.Text = 'bulk text'; $bulk.Evidence = 'file order'
    $big = New-Object 'System.Collections.Generic.List[DqixGameplayRow]'
    for ($i = 0; $i -lt 20000; $i++) { $big.Add($bulk) }
    $searchBox.Text = ''
    $familyBox.SelectedIndex = 0
    [Windows.Forms.Application]::DoEvents()
    $slowWatch = [Diagnostics.Stopwatch]::StartNew()
    # D1 regression: the virtual grid exposes a bounded table, not the DataGridView row tree, so a
    # UI Automation client that walks the window cannot drive per-row navigation over all 20,000
    # rows on the UI thread. Row children are back in bounded form: only the visible row window
    # (at most 64 rows) and their cells, with navigation that stops at the window edge.
    $gridAccessible = $grid.Grid.AccessibilityObject
    Assert ('the virtual grid accessibility is the bounded table, not the DataGridView row tree (' + $gridAccessible.GetType().Name + ')') ($gridAccessible.GetType().Name -eq 'DqixGameplayDataGridAccessibleObject' -and $gridAccessible.Role -eq [Windows.Forms.AccessibleRole]::Table)
    $boundedRows = $gridAccessible.GetChildCount()
    $lastRow = if ($boundedRows -gt 0) { $gridAccessible.GetChild($boundedRows - 1) } else { $null }
    Assert ("the bounded grid accessibility exposes 1..64 visible row children (got $boundedRows)") ($boundedRows -ge 1 -and $boundedRows -le 64 -and $null -ne $gridAccessible.GetChild(0) -and $null -ne $lastRow -and $null -eq $gridAccessible.GetChild($boundedRows))
    Assert 'a bounded row exposes its 10 typed cells with header names and values' ($null -ne $lastRow -and $lastRow.Role -eq [Windows.Forms.AccessibleRole]::Row -and $lastRow.GetChildCount() -eq 10 -and $lastRow.GetChild(0).Role -eq [Windows.Forms.AccessibleRole]::Cell -and $lastRow.GetChild(0).Name -eq 'Table : string' -and $lastRow.GetChild(4).Name -eq 'ParameterMeaning : string' -and $lastRow.GetChild(4).Value -eq [DqixGameplayData]::MeaningUnknown -and $null -eq $lastRow.GetChild(10))
    Assert 'row navigation stops at the bounded window edge instead of walking all rows' ($null -eq $lastRow.Navigate([Windows.Forms.AccessibleNavigation]::Next) -and $gridAccessible.GetChild(0).Navigate([Windows.Forms.AccessibleNavigation]::Previous) -eq $null -and $null -ne $gridAccessible.GetChild(0).Navigate([Windows.Forms.AccessibleNavigation]::FirstChild))
    Assert 'the bounded table itself has no next sibling' ($null -eq $gridAccessible.Navigate([Windows.Forms.AccessibleNavigation]::Next))
    $grid.ShowRows($big, 0)
    [Windows.Forms.Application]::DoEvents()
    $show20kMs = $slowWatch.ElapsedMilliseconds
    Assert ("showing 20,000 gameplay rows completes on the UI thread (took $show20kMs ms)") ($show20kMs -lt 3000)
    Assert 'the virtual grid reports all 20,000 shown rows at once' ($grid.RowCount -eq 20000 -and $grid.ShownRows().Count -eq 20000)
    $slowWatch.Restart()
    $familyBox.SelectedItem = 'bulk/table.bin'
    [Windows.Forms.Application]::DoEvents()
    $filter20kMs = $slowWatch.ElapsedMilliseconds
    Assert ("a family filter over 20,000 rows responds (took $filter20kMs ms)") ($filter20kMs -lt 3000 -and $grid.RowCount -eq 20000 -and $grid.SummaryText -match 'family bulk/table.bin')
    $slowWatch.Restart()
    $grid.ApplySort(8)
    [Windows.Forms.Application]::DoEvents()
    $sort20kMs = $slowWatch.ElapsedMilliseconds
    Assert ("a column sort over 20,000 rows responds (took $sort20kMs ms)") ($sort20kMs -lt 3000 -and $grid.Grid.Columns[8].HeaderCell.SortGlyphDirection -eq [Windows.Forms.SortOrder]::Ascending)
    $slowWatch.Restart()
    $grid.ShowRows($big, 0)
    [Windows.Forms.Application]::DoEvents()
    $reload20kMs = $slowWatch.ElapsedMilliseconds
    Assert ("a second 20,000-row show (the member-index reload path) responds (took $reload20kMs ms)") ($reload20kMs -lt 3000)
    $grid.ApplySort(8)
} finally { $hostForm.Dispose() }

Write-Host ("PASS: {0} gameplay-data checks (typed records, CSV and JSON, round trip, refusals, filtered grid export)." -f $checks.Count)
