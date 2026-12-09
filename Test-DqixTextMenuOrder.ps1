<#
.SYNOPSIS
Checks that the text tables are read as Script files and that menu order is what the panel and the
exports report.
.DESCRIPTION
Real-checkpoint test. The rule is the game's own: Script::ExecuteSingleInstruction at 0x020307D0 reads
a 3-byte prefix (opcode, numParams), 2 bits of type per parameter, parameters at
align4(3 + ceil(2*numParams/8)) with 4 bytes each, and a string parameter is a byte offset into the data
section resolved by Script::GetDataString at 0x02030A84. This suite proves the walk lands, that every
string is listed in menu order with its opcode and parameter index, and that the CSV, JSON and panel
carry the same fields.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\text-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixTextTable' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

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

$tablePath = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f/TEXTURE_EXPORT/assets/a001477/export/str_fms_en.bin'
if (!(Test-Path -LiteralPath $tablePath)) { throw 'The str_fms_en.bin table is required for this suite.' }

$table = [DqixTextTable]::Read([IO.File]::ReadAllBytes($tablePath), $tablePath)

# 1. The header is Script::FileHeader and the walk uses all of it.
Assert 'The header declares 30 instructions' ($table.RecordCount -eq 30)
Assert 'The data section starts at 368 with 376 bytes and 29 strings' ($table.BlobOffset -eq 368 -and $table.BlobSize -eq 376 -and $table.DeclaredStrings -eq 29)
Assert 'The walk reads every instruction the header declares' ($table.InstructionCount -eq $table.RecordCount)
Assert 'The walk stops inside the data offset' ($table.InstructionEnd -le $table.BlobOffset)
Assert 'Only 0xFF padding separates the walk from the data section' ($table.InstructionPadding -le 16 -and $table.InstructionsLand)

# 2. Every string appears in menu order with its instruction, opcode and parameter index.
Assert 'One string parameter per declared string' ($table.MenuOrder.Count -eq $table.DeclaredStrings)
$ascending = $true; $insideBlob = $true; $named = $true; $indexed = $true
$last = -1
foreach ($slot in $table.MenuOrder) {
    if ($slot.Instruction -lt $last) { $ascending = $false }
    $last = $slot.Instruction
    if ($slot.ByteOffset -lt 0 -or $slot.ByteOffset -ge $table.BlobSize) { $insideBlob = $false }
    if ([String]::IsNullOrEmpty($slot.Text)) { $named = $false }
    if ($slot.Opcode -lt 0 -or $slot.Parameter -lt 0) { $indexed = $false }
}
Assert 'Menu order runs forward through the instructions' $ascending
Assert 'Every string parameter points inside the data section' $insideBlob
Assert 'Every string parameter resolves to text' $named
Assert 'Every string parameter records its opcode and parameter index' $indexed
$opcodes = @($table.MenuOrder | ForEach-Object { $_.Opcode } | Sort-Object -Unique)
Assert 'Every string parameter carries one of the table opcodes' (($opcodes.Count -ge 1) -and (@($opcodes | Where-Object { $_ -lt 100 -or $_ -gt 103 }).Count -eq 0))

# 3. CSV and JSON carry the same fields.
$csv = [DqixTextRecords]::Csv($table)
$header = ($csv -split "`r`n")[0]
Assert 'The CSV header names instruction, opcode, parameter and byte offset' (
    $header -match 'instruction' -and $header -match 'opcode' -and $header -match 'parameter' -and $header -match 'byteOffset')
$rows = @($csv -split "`r`n" | Where-Object { $_.Length -gt 0 }).Count - 1
Assert 'The CSV has one row per string parameter' ($rows -eq $table.MenuOrder.Count)
$json = [DqixTextRecords]::Json($table) | ConvertFrom-Json
Assert 'The JSON cites Script::ExecuteSingleInstruction' ($json.slotBinding.rule -match 'ExecuteSingleInstruction')
Assert 'The JSON cites Script::GetDataString' ($json.slotBinding.rule -match 'GetDataString')
Assert 'The JSON names the instruction address' ($json.slotBinding.rule -match '0x020307D0')
Assert 'The JSON counts the string parameters' ($json.slotBinding.stringParameters -eq $table.MenuOrder.Count)
Assert 'The JSON keeps the inside-a-string count' ($json.slotBinding.insideStringParameters -ge 0 -and $json.slotBinding.insideStringParameters -le $table.MenuOrder.Count)
Assert 'The JSON no longer says the binding is uninterpreted' ($json.slotBinding.order -eq 'menu')
$first = $json.strings[0]
Assert 'The first JSON string carries instruction, opcode, parameter and offset' (
    $null -ne $first.instruction -and $null -ne $first.opcode -and $null -ne $first.parameter -and $null -ne $first.byteOffset)

# 4. Converted export: text and JSON in menu order, and the guards still hold.
$out = Join-Path $run 'export'
$summary = [DqixTextActions]::Export($tablePath, $out)
Assert 'The converted export writes the text and JSON files' ((Test-Path -LiteralPath (Join-Path $out 'str_fms_en.txt')) -and (Test-Path -LiteralPath (Join-Path $out 'str_fms_en.json')))
$lines = [IO.File]::ReadAllLines((Join-Path $out 'str_fms_en.txt'))
Assert 'The text file has one line per string parameter' ($lines.Count -eq $table.MenuOrder.Count)
Assert 'The first text line carries its instruction and opcode' ($lines[0] -match '^#\d+ opcode \d+ p\d+ @\d+')
$savedJson = Get-Content -LiteralPath (Join-Path $out 'str_fms_en.json') -Raw | ConvertFrom-Json
Assert 'The written JSON cites the same rule' ($savedJson.slotBinding.rule -match '0x02030A84')
Refused 'The converted export refuses a folder that already holds files' { [DqixTextActions]::Export($tablePath, $out) } 'already holds files'

# 5. Panel: menu order is the default, and file order is still available.
$panel = [DqixTextBrowser]::new()
$panel.LoadFromDirectory((Split-Path -Parent $tablePath))
$panel.SelectTable('str_fms_en.bin')
Assert 'The panel opens in menu order' ($panel.OrderIsMenuOrder)
Assert 'The panel has one menu-order row per string parameter' ($panel.SelectedMenuOrderCount -eq $table.MenuOrder.Count)
Assert 'The panel status names the rule and its addresses' ($panel.StatusText -match 'ExecuteSingleInstruction' -and $panel.StatusText -match '0x02030A84')
$panel.SetOrder($false)
Assert 'The panel can still show the file order' (!$panel.OrderIsMenuOrder)
Assert 'The file order keeps every string' ($panel.StringCount -ge $table.Strings.Count)
$panel.SetOrder($true)

# A table file outside the loaded folder opens by path: this is how a catalog member reaches this panel.
$opened = Join-Path $run 'str_opened.bin'
[IO.File]::WriteAllBytes($opened, [IO.File]::ReadAllBytes($tablePath))
$tablesBefore = $panel.TableCount
Assert 'The text panel opens a table file by path' ($panel.OpenFile($opened) -and $panel.TableCount -eq $tablesBefore + 1 -and $panel.SelectedTablePath -eq $opened)
[IO.File]::WriteAllBytes((Join-Path $run 'not_a_table.bin'), [byte[]](1,2,3,4,5,6,7,8))
Assert 'A file that does not parse is refused, not shown as an empty table' (!$panel.OpenFile((Join-Path $run 'not_a_table.bin')) -and $panel.TableCount -eq $tablesBefore + 1)
$panel.Dispose()

[ordered]@{ Status = 'passed'; Assertions = $checks.Count; Checks = $checks.ToArray() } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) text menu-order assertions. Evidence: $run"
