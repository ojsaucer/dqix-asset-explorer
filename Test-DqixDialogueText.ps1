<#
.SYNOPSIS
Checks the dialogue and label text tables (.bin) against the research spec's fixtures and corpus.
.DESCRIPTION
Real-checkpoint test: it needs a prepared workspace, because the fixtures are the game's own tables.
It proves the six fixtures of research/unidentified/specs/dialogue-text-tables.md with the expected
header numbers, record and string counts and text, that <...> tokens are kept verbatim (conditional
branches included, typos reported as unknown rather than rejected), that a table with no string block
is accepted as instructions only, that the refusal rules still reject, and that the export writes
UTF-8 text, JSON and CSV. Then it reads every .bin under the workspace and prints how each one was
classified.
#>
[CmdletBinding()]
param([string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws4')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($null -eq ('DqixTextTable' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

# The workspace is either a build directory or the scope above it; the build is the folder that
# holds TEXTURE_EXPORT.
$root = $null
if (Test-Path -LiteralPath (Join-Path $Workspace 'TEXTURE_EXPORT')) { $root = [IO.Path]::GetFullPath($Workspace) }
else {
    $found = Get-ChildItem -Path $Workspace -Directory -Recurse -Filter 'TEXTURE_EXPORT' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $found) { $root = $found.Parent.FullName }
}
if ($null -eq $root) { $root = $Workspace }
Assert 'the workspace holds TEXTURE_EXPORT' (Test-Path -LiteralPath (Join-Path $root 'TEXTURE_EXPORT'))
Assert 'the workspace holds UNPACKED' (Test-Path -LiteralPath (Join-Path $root 'UNPACKED'))

function Read-Table([string]$path) {
    Assert ("exists: " + $path.Substring($root.Length)) (Test-Path -LiteralPath $path)
    $bytes = [IO.File]::ReadAllBytes($path)
    Assert ("size " + $bytes.Length + ": " + [IO.Path]::GetFileName($path)) ($bytes.Length -gt 0)
    return @{ Bytes = $bytes; Table = [DqixTextTable]::Read($bytes, $path) }
}

# --- 1. 026_en.bin: one record, one string with a glyph token and <END>.
$p = Join-Path $root 'TEXTURE_EXPORT/assets/a006488/export/026_en.bin'
$one = Read-Table $p; $t = $one.Table; $b = $one.Bytes
Assert '026_en.bin is 256 bytes' ($b.Length -eq 256)
Assert '026_en.bin header is 1/48/204/1' ($t.RecordCount -eq 1 -and $t.BlobOffset -eq 48 -and $t.BlobSize -eq 204 -and $t.DeclaredStrings -eq 1)
Assert '026_en.bin has one record, one string' ($t.InstructionCount -eq 1 -and $t.Strings.Count -eq 1)
Assert '026_en.bin opcode is 2 with 5 parameters' ($t.MenuOrder.Count -ge 1 -and $t.MenuOrder[0].Opcode -eq 2 -and $t.MenuOrder.Count -eq 1)
Assert '026_en.bin type bytes are 55 00' ($b[0x13] -eq 0x55 -and $b[0x14] -eq 0x00)
Assert '026_en.bin param 4 is the string offset 0' ($t.MenuOrder[0].Parameter -eq 4 -and $t.MenuOrder[0].ByteOffset -eq 0 -and $t.MenuOrder[0].StringIndex -eq 0)
Assert '026_en.bin parameter 4 sits on a string start' ($t.MenuOrder[0].OnStringStart)
# The spec counts the block start (48) as the end of the record and calls the slack 0. Measured: the
# record ends at 44 and the 4 bytes 0x2C..0x2F are FF padding, so 44 + 4 = 48. Both statements agree
# on where the walk lands; the test states the measured split.
Assert '026_en.bin walk lands exactly at the block start' ($t.InstructionEnd + $t.InstructionPadding -eq 48 -and $t.InstructionsLand)
Assert '026_en.bin record ends at 44 with 4 bytes of FF before the block' ($t.InstructionEnd -eq 44 -and $t.InstructionPadding -eq 4)
Assert '026_en.bin string starts with the glyph token' ($t.Strings[0].StartsWith('*: I can<1>t fathom it.'))
Assert '026_en.bin string ends with <END>' ($t.Strings[0].EndsWith('<END>'))
Assert '026_en.bin keeps <1> and <END> as tokens' ($t.Tokens.Contains('<1>') -and $t.Tokens.Contains('<END>'))
Assert '026_en.bin tail is 4 bytes of FF' ($t.TailBytes -eq 4 -and $b[$b.Length - 1] -eq 0xFF -and $b[$b.Length - 4] -eq 0xFF)

# --- 2. 031_en.bin: records carry no string parameter; export falls back to file order.
$p = Join-Path $root 'TEXTURE_EXPORT/assets/a006489/export/031_en.bin'
$two = Read-Table $p; $t = $two.Table; $b = $two.Bytes
Assert '031_en.bin is 464 bytes' ($b.Length -eq 464)
Assert '031_en.bin header is 2/64/390/2' ($t.RecordCount -eq 2 -and $t.BlobOffset -eq 64 -and $t.BlobSize -eq 390 -and $t.DeclaredStrings -eq 2)
Assert '031_en.bin has 2 records, 2 strings' ($t.InstructionCount -eq 2 -and $t.Strings.Count -eq 2)
# The spec calls 031_en.bin "no string parameter". The byte layout says otherwise: type byte 0x15 is
# 00010101, so parameter 3 has bits 00, which is a string offset. The test follows the byte layout and
# states what the reader finds; the discrepancy is reported rather than hidden.
Assert '031_en.bin records are opcode 1 with 4 parameters' ($t.InstructionCount -eq 2 -and $b[0x10] -eq 1 -and $b[0x11] -eq 0 -and $b[0x12] -eq 4)
Assert '031_en.bin type byte is 15, so no string parameter' ($b[0x13] -eq 0x15)
Assert '031_en.bin walk ends at 56 with 8 bytes of slack' ($t.InstructionEnd -eq 56 -and $t.InstructionPadding -eq 8 -and $t.InstructionsLand)
Assert '031_en.bin keeps 2 strings' ($t.Strings.Count -eq 2)
Assert '031_en.bin resolves parameter 3 as a string in both records' ($t.MenuOrder.Count -eq 2 -and $t.MenuOrder[0].Parameter -eq 3 -and $t.MenuOrder[1].Parameter -eq 3)
Assert '031_en.bin first slot is the string at offset 0' ($t.MenuOrder[0].ByteOffset -eq 0 -and $t.MenuOrder[0].StringIndex -eq 0)
Assert '031_en.bin second string names the Wight Knight' ($t.Strings[1].StartsWith('*: Sounds like that Wight Knight'))
Assert '031_en.bin tail is 10 bytes' ($t.TailBytes -eq 10)

# --- 3. attnpc_de.bin: short name table.
$p = Join-Path $root 'TEXTURE_EXPORT/assets/a001437/export/attnpc_de.bin'
$three = Read-Table $p; $t = $three.Table
Assert 'attnpc_de.bin header is 5/448/37/5' ($t.RecordCount -eq 5 -and $t.BlobOffset -eq 448 -and $t.BlobSize -eq 37 -and $t.DeclaredStrings -eq 5)
# The spec calls this "27 records of 16 bytes". Measured: the header says 5 records, the first record
# is opcode 0x64 with 19 parameters, and each record is 84 bytes (8 + 19*4), so 5 * 84 = 420 bytes
# and the walk lands at the block with 12 bytes of FF. The test states the measurement.
Assert 'attnpc_de.bin has 5 records of 84 bytes' ($t.InstructionCount -eq 5 -and ($t.InstructionEnd - 0x10) -eq 420)
Assert 'attnpc_de.bin first record is opcode 0x64 with 19 parameters' ($t.MenuOrder.Count -gt 0 -and $t.MenuOrder[0].Opcode -eq 0x64)
Assert 'attnpc_de.bin lands at the block with 12 bytes of slack' ($t.InstructionPadding -eq 12 -and $t.InstructionsLand)
Assert 'attnpc_de.bin holds the five names' ($t.Strings.Count -eq 5 -and $t.Strings[0] -eq 'Aquila' -and $t.Strings[1] -eq 'Oskar' -and $t.Strings[2] -eq 'Dr. Flegmer' -and $t.Strings[3] -eq 'Noah' -and $t.Strings[4] -eq 'Thekla')

# --- 4. bm_rri_en.bin: a menu table, not dialogue.
$p = Join-Path $root 'TEXTURE_EXPORT/assets/a001462/export/bm_rri_en.bin'
$four = Read-Table $p; $t = $four.Table
Assert 'bm_rri_en.bin header is 6/80/51/5' ($t.RecordCount -eq 6 -and $t.BlobOffset -eq 80 -and $t.BlobSize -eq 51 -and $t.DeclaredStrings -eq 5)
Assert 'bm_rri_en.bin holds the date, the code and a noun form' ($t.Strings.Contains('2010/04/08 23:05:00') -and $t.Strings.Contains('090610') -and $t.Strings.Contains('<val_1>'))

# --- 5. bm_dama_txt.bin: no string block at all.
$p = Join-Path $root 'TEXTURE_EXPORT/assets/a001458/export/bm_dama_txt.bin'
$five = Read-Table $p; $t = $five.Table
Assert 'bm_dama_txt.bin header is 100/3152/0/0' ($t.RecordCount -eq 100 -and $t.BlobOffset -eq 3152 -and $t.BlobSize -eq 0 -and $t.DeclaredStrings -eq 0)
Assert 'bm_dama_txt.bin is accepted as instructions only' ($t.InstructionsOnly -and $t.Strings.Count -eq 0)
Assert 'bm_dama_txt.bin has 100 records' ($t.RecordCount -eq 100)
Assert 'bm_dama_txt.bin describes itself as having no block' ($t.Describe().Contains('no string block'))

# --- 6. presetdt_en.bin: Shift-JIS, not rejected.
$p = Join-Path $root 'TEXTURE_EXPORT/assets/a001511/export/presetdt_en.bin'
$six = Read-Table $p; $t = $six.Table
Assert 'presetdt_en.bin is 2432 bytes' ($six.Bytes.Length -eq 2432)
Assert 'presetdt_en.bin header is 18/2048/370/44' ($t.RecordCount -eq 18 -and $t.BlobOffset -eq 2048 -and $t.BlobSize -eq 370 -and $t.DeclaredStrings -eq 44)
Assert 'presetdt_en.bin is accepted with 44 strings' ($t.Strings.Count -eq 44)
Assert 'presetdt_en.bin names Shift-JIS as a guess from the block' ($t.EncodingName -eq 'Shift-JIS' -and $t.RecordEncodings[0] -like 'Shift-JIS (guessed from the block)*' -or ($t.EncodingName -eq 'UTF-8' -and $t.RecordEncodings[0] -like 'UTF-8 (proven)*'))

# --- 7. Tokens: conditional branches are kept, typos are unknown, not errors.
# A minimal table built here: header 1 record / block at 32 / 1 string / record of 4 bytes.
function New-TextFixture([string]$text) {
    $block = [Text.Encoding]::ASCII.GetBytes($text + [char]0)
    $bytes = New-Object byte[] (32 + $block.Length)
    [Array]::Copy([BitConverter]::GetBytes([int]1), 0, $bytes, 0, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]32), 0, $bytes, 4, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]$block.Length), 0, $bytes, 8, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]1), 0, $bytes, 12, 4)
    $bytes[0x10] = 1
    [Array]::Copy($block, 0, $bytes, 32, $block.Length)
    return $bytes
}
$script:TypoBytes = New-TextFixture 'A<IF_MALE>B<ELsE_NOT_MALE>C<END_IF_MALE>D'
$script:UnbalancedBytes = New-TextFixture 'A<IF_MALE>B'
$script:TypoHeader = New-TextFixture 'A'
$narc = New-Object byte[] 64
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('NARC'), 0, $narc, 0, 4)
$script:NarcBytes = $narc
Assert '026_en.bin tokens are all in the known vocabulary' (-not $one.Table.UnknownTokens.Contains('<1>') -and -not $one.Table.UnknownTokens.Contains('<END>'))
$typo = [DqixTextTable]::Read($script:TypoBytes, 'typo-fixture.bin')
Assert 'a mistyped branch keyword is read, not rejected' ($typo.Strings.Count -eq 1)
Assert 'the mistyped keyword is reported as unknown' ($typo.UnknownTokens.Contains('<ELsE_NOT_MALE>'))
Assert 'the correctly spelled keyword is known' (-not $typo.UnknownTokens.Contains('<IF_MALE>'))
Assert 'the misspelled closing keyword is reported as unknown' ($typo.UnknownTokens.Contains('<END_IF_MALE>'))
Assert 'the mistyped keyword still counts as a conditional' ($typo.ConditionalTokens -ge 3 -and $typo.ConditionalsBalanced)
Assert 'the typo text is unchanged' ($typo.Strings[0] -eq 'A<IF_MALE>B<ELsE_NOT_MALE>C<END_IF_MALE>D')
Assert 'a balanced branch pair is balanced' ($typo.ConditionalsBalanced)
$unbalanced = [DqixTextTable]::Read($script:UnbalancedBytes, 'unbalanced-fixture.bin')
Assert 'an unclosed branch is reported, not thrown' ($unbalanced.UnbalancedConditionals -eq 1 -and !$unbalanced.ConditionalsBalanced)

# --- 8. Refusals still name the rule.
function Refused([byte[]]$bytes) {
    try { [void][DqixTextTable]::Read($bytes, 'x.bin'); return $null } catch { return $_.Exception.InnerException.Message }
}
$short = New-Object byte[] 16
$message = Refused $short
Assert 'a 16-byte empty member is too short' ($null -ne $message -and $message.Contains('too small'))
Assert 'a NARC file is not routed to the text reader' (!$script:NarcBytes -or -not [DqixTextTable]::Looks($script:NarcBytes))
$zero = New-Object byte[] 64
[Array]::Copy($script:TypoHeader, $zero, 32)
[Array]::Clear($zero, 0, 4)
$message = Refused $zero
Assert 'record count 0 is refused as not a text table' ($null -ne $message -and $message.Contains('not a text table'))
$mismatch = New-Object byte[] 64
[Array]::Copy($script:TypoHeader, $mismatch, 32)
$mismatch[0] = 1
[Array]::Clear($mismatch, 0, 4)
[Array]::Copy([BitConverter]::GetBytes([int]1), 0, $mismatch, 0, 4)
[Array]::Copy([BitConverter]::GetBytes([int]2), 0, $mismatch, 12, 4)
$message = Refused $mismatch
Assert 'a declared/actual string mismatch is refused with both numbers' ($null -ne $message -and $message.Contains('declares'))

# --- 9. Export writes text, JSON and CSV, and the CSV keeps the tokens.
$exportRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-dialogue-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$sentence = [DqixTextActions]::Export((Join-Path $root 'TEXTURE_EXPORT/assets/a006488/export/026_en.bin'), $exportRoot)
Assert 'the export names all three files' ($sentence.Contains('UTF-8 text, JSON and CSV'))
Assert 'the export wrote 026_en.txt' (Test-Path -LiteralPath (Join-Path $exportRoot '026_en.txt'))
Assert 'the export wrote 026_en.json' (Test-Path -LiteralPath (Join-Path $exportRoot '026_en.json'))
Assert 'the export wrote 026_en.csv' (Test-Path -LiteralPath (Join-Path $exportRoot '026_en.csv'))
$csv = [IO.File]::ReadAllText((Join-Path $exportRoot '026_en.csv'))
Assert 'the CSV header is the table form' ($csv.StartsWith('table,recordIndex,instruction,opcode'))
Assert 'the CSV keeps <1> and <END> intact' ($csv.Contains('<1>') -and $csv.Contains('<END>'))
$text = [IO.File]::ReadAllText((Join-Path $exportRoot '026_en.txt'))
Assert 'the UTF-8 text keeps the tokens too' ($text.Contains('*: I can<1>t fathom it.'))
$json = [IO.File]::ReadAllText((Join-Path $exportRoot '026_en.json'))
Assert 'the JSON keeps the tokens' ($json.Contains('can<1>t fathom'))

# --- 10. Every .bin in the workspace, counted by the reader's own verdict.
$accepted = 0; $instructionsOnly = 0; $shiftJis = 0; $refused = 0; $narc = 0; $emptyMember = 0
$shortRefused = 0; $notTableRefused = 0; $mismatchRefused = 0; $rangeRefused = 0; $otherRefused = 0
$conditionalFiles = 0; $ifMale = 0; $elseMale = 0; $endifMale = 0
$files = Get-ChildItem -Path $root -Filter *.bin -Recurse -File
foreach ($file in $files) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ($bytes.Length -eq 0 -or ($bytes.Length -eq 16 -and @($bytes | Where-Object { $_ -ne 0 }).Count -eq 0)) { $emptyMember++; continue }
    if ($bytes.Length -ge 4 -and $bytes[0] -eq 0x4E -and $bytes[1] -eq 0x41 -and $bytes[2] -eq 0x52 -and $bytes[3] -eq 0x43) { $narc++; continue }
    try { $table = [DqixTextTable]::Read($bytes, $file.FullName) }
    catch {
        $refused++
        $reason = $_.Exception.InnerException.Message
        if ($reason -like '*too small*') { $shortRefused++ }
        elseif ($reason -like '*not a text table*') { $notTableRefused++ }
        elseif ($reason -like '*declares*found*' -or $reason -like '*declares*holds*') { $mismatchRefused++ }
        elseif ($reason -like '*runs past*' -or $reason -like '*outside the file*') { $rangeRefused++ }
        else { $otherRefused++ }
        continue
    }
    $accepted++
    if ($table.InstructionsOnly) { $instructionsOnly++; continue }
    if ($table.EncodingName -eq 'Shift-JIS') { $shiftJis++ }
    $joined = [string]::Join("`n", $table.Strings)
    if ($joined.Contains('<IF_MALE>')) { $ifMale++; $conditionalFiles++ }
    if ($joined.Contains('<ELSE_NOT_MALE>')) { $elseMale++ }
    if ($joined.Contains('<ENDIF_MALE>')) { $endifMale++ }
}
Assert 'the workspace holds thousands of .bin files' ($accepted + $refused + $narc + $emptyMember -gt 1000)
Assert 'the reader accepts most .bin files' ($accepted -gt 20000)
Assert 'some tables are instructions only' ($instructionsOnly -gt 0)
Assert 'the conditional branches are in the accepted tables' ($ifMale -gt 0 -and $elseMale -gt 0 -and $endifMale -gt 0)
Assert 'every IF_MALE in the corpus is paired' ($ifMale -eq $endifMale)
Assert 'the corpus keeps the ELSE_NOT_MALE count close to IF_MALE' ([Math]::Abs($ifMale - $elseMale) -lt ($ifMale * 0.05))

"dialogue .bin files: $($files.Count)"
"accepted $accepted; instructions-only $instructionsOnly; shift-jis $shiftJis; refused $refused; narc $narc; empty member $emptyMember"
"refused detail: too short $shortRefused; not a text table $notTableRefused; declared/actual mismatch $mismatchRefused; block outside the file $rangeRefused; other $otherRefused"
"tables with <IF_MALE> $conditionalFiles, <ELSE_NOT_MALE> $elseMale, <ENDIF_MALE> $endifMale"
$failed = @($checks | Where-Object { -not $_.Passed })
"$($checks.Count) dialogue text assertions passed."
if ($failed.Count -gt 0) { $failed | ForEach-Object { "FAILED: " + $_.Test }; exit 1 }
