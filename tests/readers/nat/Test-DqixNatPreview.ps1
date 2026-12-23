# Synthetic checks for the NAT data-table preview reader and panel. No ROM or workspace is read.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-nat-preview-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ($null -eq ('DqixNatPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }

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

# bstr: 12-byte head, id at +4, one text at +0x0C, zero padding.
$bstrText = '//Zoma// Hi<END>'
$bstrLen = 12 + [Text.Encoding]::UTF8.GetByteCount($bstrText) + 1 + 4
[byte[]]$bstr = New-Buffer $bstrLen
Put16 $bstr 0 1
Put16 $bstr 2 0x16
Put32 $bstr 4 503
Put32 $bstr 8 0
[void](PutText $bstr 12 $bstrText)
$p = [DqixNatPreview]::Read($bstr, 'bstr503_en.nat')
Assert 'bstr parses' ($p.Status -eq 'ok' -and $p.Family -eq 'bstr' -and $p.Rows.Count -eq 1)
Assert 'bstr row carries id and text' ($p.Rows[0][0] -eq '503' -and $p.Rows[0][3] -eq $bstrText)

$bad = [byte[]]$bstr.Clone()
Put32 $bad 4 999
$p = [DqixNatPreview]::Read($bad, 'bstr503_en.nat')
Assert 'bstr member number mismatch is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'does not match head id')

# String bank: generic NAT control count=2, string size=11, records at +4, text at 20.
[byte[]]$bank = New-Buffer 31
Put32 $bank 0 (2 -bor (11 -shl 12))
Put32 $bank 4 7
Put32 $bank 8 0
Put32 $bank 12 8
Put32 $bank 16 6
[void](PutText $bank 20 "alpha`0beta`0")
$p = [DqixNatPreview]::Read($bank, 'article_en.nat')
Assert 'string bank parses two entries' ($p.Status -eq 'ok' -and $p.Family -eq 'article' -and $p.Rows.Count -eq 2)
Assert 'string bank rows carry id and text' ($p.Rows[0][1] -eq '7' -and $p.Rows[0][3] -eq 'alpha' -and $p.Rows[1][1] -eq '8' -and $p.Rows[1][3] -eq 'beta')
$badBank = [byte[]]$bank.Clone()
Put32 $badBank 0 (2 -bor (10 -shl 12))
$p = [DqixNatPreview]::Read($badBank, 'article_en.nat')
Assert 'string bank string size mismatch is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'string size')

# itemexpl: count 1, string size 9, one 8-byte record, text base 12.
[byte[]]$expl = New-Buffer 21
Put32 $expl 0 (1 -bor (9 -shl 12))
Put32 $expl 4 12170
Put32 $expl 8 0
[void](PutText $expl 12 "An item.`0")
$p = [DqixNatPreview]::Read($expl, 'itemexpl_en.nat')
Assert 'itemexpl parses' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][1] -eq '12170' -and $p.Rows[0][3] -eq 'An item.')

# itemname: 16-byte record with name/plural offsets into the tail at 20.
[byte[]]$iname = New-Buffer 45
Put16 $iname 0 1
Put16 $iname 2 0
Put32 $iname 4 0
Put32 $iname 8 12
Put16 $iname 12 0x1041
Put16 $iname 14 4
Put16 $iname 16 12170
Put16 $iname 18 0
[void](PutText $iname 20 "wonder helm`0wonder helms`0")
$p = [DqixNatPreview]::Read($iname, 'itemname_en.nat')
Assert 'itemname parses' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][1] -eq '12170' -and $p.Rows[0][2] -eq 'wonder helm' -and $p.Rows[0][3] -eq 'wonder helms')

# Equipment: N=2, item records at 0x10, stats records at 0x10+32N, names at 64N+100.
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
$p = [DqixNatPreview]::Read($equip, 'itemdt_a_en.nat')
Assert 'equipment parses two entries' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 2 -and $p.Rows[0][1] -eq '12170' -and $p.Rows[1][1] -eq '12171')
Assert 'equipment stats decode from stats block' ($p.Rows[0][2] -eq '0' -and $p.Rows[0][3] -eq '7' -and $p.Rows[0][4] -eq '3' -and $p.Rows[0][5] -eq '5' -and $p.Rows[1][2] -eq '1' -and $p.Rows[1][3] -eq '9' -and $p.Rows[1][4] -eq '4' -and $p.Rows[1][5] -eq '6')
Assert 'equipment mending is 10 bits at 128 and does not overlap maxHp' ($p.Rows[0][9] -eq '11' -and $p.Rows[0][10] -eq '3' -and $p.Rows[0][11] -eq '5')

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
$p = [DqixNatPreview]::Read($equipBad, 'itemdt_a_en.nat')
Assert 'equipment names count mismatch is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'holds 2 names for 1 entries')

# Tools: N=1, records at 32, names at 32N+100=132.
[byte[]]$tools = New-Buffer 137
Put16 $tools 0 1
Put32 $tools 8 5
Put16 $tools 36 22000
Put16 $tools 38 4
Put16 $tools 40 65535
[void](PutText $tools 132 "herb`0")
$p = [DqixNatPreview]::Read($tools, 'itemdt_t_en.nat')
Assert 'tools parse one record' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][1] -eq '22000' -and $p.Rows[0][2] -eq '4' -and $p.Rows[0][3] -eq '65535')
Assert 'tools note says names are not joined' ($p.Note -match 'not proved')

# Stride 8 with one text offset landing at recordEnd.
[byte[]]$stride = New-Buffer 18
Put32 $stride 0 (1 + (6 -shl 12))
Put32 $stride 4 5
Put32 $stride 8 0
[void](PutText $stride 12 "hello`0")
$p = [DqixNatPreview]::Read($stride, 'mon_trv1_en.nat')
Assert 'stride parses one text row' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][4] -eq 'hello')

# item_tmn: one 16-byte record, tail name at 20.
[byte[]]$tmn = New-Buffer 25
Put32 $tmn 0 (1 + (5 -shl 12))
Put32 $tmn 16 22000
[void](PutText $tmn 20 "name`0")
$p = [DqixNatPreview]::Read($tmn, 'item_tmn_en.nat')
Assert 'item_tmn parses one record' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][5] -eq '22000')
Assert 'item_tmn note keeps names unjoined' ($p.Note -match 'not joined')

# itemplace2: one 8-byte record and a raw tail.
[byte[]]$side = New-Buffer 16
Put32 $side 0 1
Put32 $side 4 2998
Put32 $side 8 0x00012F8A
$p = [DqixNatPreview]::Read($side, 'itemplace2.nat')
Assert 'itemplace2 parses one record' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][1] -eq '12170' -and $p.Rows[0][2] -eq '1' -and $p.Rows[0][3] -eq '2998')

# mon_btldata: count masks the low 12 bits; head 0x1001 parses one 132-byte record.
[byte[]]$btl = New-Buffer (4 + 132)
Put32 $btl 0 0x1001
Put16 $btl 4 42
$p = [DqixNatPreview]::Read($btl, 'mon_btldata.nat')
Assert 'mon_btldata count uses low 12 bits (head 0x1001 parses 1 row)' ($p.Status -eq 'ok' -and $p.Rows.Count -eq 1 -and $p.Rows[0][1] -eq '42')

# Named refusals for unproved layouts.
[byte[]]$tiny = New-Buffer 4
foreach ($case in @(
    @{ Name = 'itemdt_en.nat'; Pattern = 'combined itemdt layout not proved' },
    @{ Name = 'itemdt_def.nat'; Pattern = 'itemdt_def layout raw' },
    @{ Name = 'enchab_en.nat'; Pattern = 'head count/text-size split does not apply' },
    @{ Name = 'mons_info2.nat'; Pattern = 'text starts 32,301' },
    @{ Name = 'verinfo.nat'; Pattern = 'count 27/text size 0' },
    @{ Name = 'unknown.nat'; Pattern = 'no NAT reader' })) {
    $p = [DqixNatPreview]::Read($tiny, $case.Name)
    Assert ("refusal " + $case.Name) ($p.Status -eq 'refused' -and $p.Reason -match $case.Pattern)
}

# Headless panel: dynamic columns, controls, bitmap render, export and loose-file member path.
$panel = New-Object DqixNatPreviewPanel
$shown = $panel.ShowNat($bstr, 'bstr503_en.nat')
Assert 'panel shows parsed rows' ($shown.Status -eq 'ok' -and $panel.RowCount -eq 1)
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'NatPreviewGrid' -and [DqixNatPreviewPanel]::MissingControls($report).Count -eq 0)
$bmp = $shown.RenderTableBitmap(640, 360, 100)
Assert 'panel preview renders a bitmap' ($null -ne $bmp -and $bmp.Width -eq 640 -and $bmp.Height -eq 360)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'panel export writes a PNG' ((Test-Path -LiteralPath $export.PngPath) -and (![string]::IsNullOrEmpty($export.PngSHA256)))

$loose = Join-Path $run 'bstr503_en.nat'
[IO.File]::WriteAllBytes($loose, $bstr)
$loosePreview = $panel.ShowMember($loose, 'bstr503_en.nat')
Assert 'panel ShowMember reads a loose NAT file' ($loosePreview.Status -eq 'ok' -and $panel.RowCount -eq 1)
$missing = $panel.ShowMember((Join-Path $run 'missing.gp2'), 'bstr503_en.nat')
Assert 'panel ShowMember names a missing archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing')

Write-Host ("NAT preview checks passed: " + $script:passed)
exit 0
