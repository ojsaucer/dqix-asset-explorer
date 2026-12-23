# Synthetic checks for the BEFF effect-table preview reader and panel. No ROM or workspace is read.
# Run with Windows PowerShell -STA so the WinForms panel can be constructed.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-beff-preview-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ($null -eq ('DqixBeffPreview' -as [type])) { . (Join-Path $root 'scripts\CompileAll2.ps1') }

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
function PutFloat([byte[]]$b, [int]$at, [single]$v) {
    $bytes = [BitConverter]::GetBytes([single]$v)
    [Array]::Copy($bytes, 0, $b, $at, 4)
}
function PutKeyFloat([byte[]]$b, [int]$at, [long]$key, [single]$v) {
    Put32 $b $at $key
    PutFloat $b ($at + 4) $v
}
function PutScale([byte[]]$b, [int]$at, [long]$key, [single]$x, [single]$y, [single]$rand) {
    Put32 $b $at $key
    PutFloat $b ($at + 4) $x
    PutFloat $b ($at + 8) $y
    PutFloat $b ($at + 12) $rand
}
function PutPos([byte[]]$b, [int]$at, [long]$key, [single]$x, [single]$y, [single]$z) {
    Put32 $b $at $key
    PutFloat $b ($at + 4) $x
    PutFloat $b ($at + 8) $y
    PutFloat $b ($at + 12) $z
}
function PutAngle([byte[]]$b, [int]$at, [long]$key, [single]$angle, [single]$rand) {
    Put32 $b $at $key
    PutFloat $b ($at + 4) $angle
    PutFloat $b ($at + 8) $rand
}
function Find-Row($Preview, [string]$Section, [string]$Track, [string]$Index) {
    foreach ($row in $Preview.Rows) {
        if ($row[0] -eq $Section -and $row[1] -eq $Track -and $row[2] -eq $Index) { return ,$row }
    }
    return $null
}

# Variant A: header[8]=0xa8, 9 offsets, H0 4 tracks, H1 9 tracks, H2 1, H3 3+position,
# H4 4 bytes, H5 7 bytes, H6 color/alpha, H7 2 scale tracks, H8 base+angle track.
function New-BeffVariantA {
    [byte[]]$b = New-Buffer 0x1DC
    $h = @(0x24, 0x34, 0x64, 0x6C, 0x84, 0x88, 0x90, 0x9C, 0xA8)
    for ($i = 0; $i -lt 9; $i++) { Put32 $b ($i * 4) $h[$i] }
    Put32 $b 0x24 0xB4; Put32 $b 0x28 0; Put32 $b 0x2C 1; Put16 $b 0x30 0
    for ($i = 0; $i -lt 9; $i++) { Put32 $b (0x34 + $i * 4) (0x120 + $i * 8); $b[0x58 + $i] = 1 }
    Put32 $b 0x64 0x168; $b[0x68] = 1
    Put32 $b 0x6C 0x170; Put32 $b 0x70 0x178; Put32 $b 0x74 0x180; Put32 $b 0x78 0x188
    $b[0x7C] = 1; $b[0x7D] = 1; $b[0x7E] = 1; $b[0x7F] = 1
    $b[0x84] = 100; $b[0x85] = 1; $b[0x86] = 1; $b[0x87] = 0
    $b[0x88] = 40; $b[0x8D] = 1
    Put32 $b 0x90 0x198; Put32 $b 0x94 0x1A0; $b[0x98] = 1; $b[0x99] = 2
    Put32 $b 0x9C 0x1B0; Put32 $b 0xA0 0x1C0; $b[0xA4] = 1; $b[0xA5] = 1
    Put16 $b 0xA8 0; $b[0xAA] = 0; Put32 $b 0xAC 0x1D0; $b[0xB0] = 1
    for ($i = 0; $i -lt 4; $i++) { Put32 $b (0xB4 + $i * 4) (0x100 + $i * 8); $b[0xC4 + $i] = 1 }
    PutKeyFloat $b 0x100 1 0.5
    PutKeyFloat $b 0x108 2 1.5
    PutKeyFloat $b 0x110 3 2.5
    PutKeyFloat $b 0x118 4 3.5
    for ($i = 0; $i -lt 9; $i++) { PutKeyFloat $b (0x120 + $i * 8) ($i + 1) ([single]($i + 1)) }
    PutKeyFloat $b 0x168 10 7.5
    PutKeyFloat $b 0x170 11 1.25
    PutKeyFloat $b 0x178 12 2.25
    PutKeyFloat $b 0x180 13 3.25
    PutPos $b 0x188 14 1 2 3
    Put32 $b 0x198 0; Put32 $b 0x19C 0x7FFF
    Put32 $b 0x1A0 0; Put32 $b 0x1A4 31
    Put32 $b 0x1A8 5; Put32 $b 0x1AC 16
    PutScale $b 0x1B0 0 2 3 0
    PutScale $b 0x1C0 1 4 5 10
    PutAngle $b 0x1D0 0 45 0
    return ,$b
}

# Variant B: header[8]=0xa4, H7/H8 pointer+count at +0/+4, H0 track table at 0xac.
function New-BeffVariantB {
    [byte[]]$b = New-Buffer 0x1D8
    $h = @(0x24, 0x34, 0x64, 0x6C, 0x84, 0x88, 0x90, 0x9C, 0xA4)
    for ($i = 0; $i -lt 9; $i++) { Put32 $b ($i * 4) $h[$i] }
    Put32 $b 0x24 0xAC; Put32 $b 0x28 0; Put32 $b 0x2C 1; Put16 $b 0x30 0
    for ($i = 0; $i -lt 9; $i++) { Put32 $b (0x34 + $i * 4) (0x120 + $i * 8); $b[0x58 + $i] = 1 }
    Put32 $b 0x64 0x168; $b[0x68] = 1
    Put32 $b 0x6C 0x170; Put32 $b 0x70 0x178; Put32 $b 0x74 0x180; Put32 $b 0x78 0x188
    $b[0x7C] = 1; $b[0x7D] = 1; $b[0x7E] = 1; $b[0x7F] = 1
    $b[0x84] = 100; $b[0x85] = 1; $b[0x86] = 1; $b[0x87] = 0
    $b[0x88] = 40; $b[0x8D] = 1
    Put32 $b 0x90 0x198; Put32 $b 0x94 0x1A0; $b[0x98] = 1; $b[0x99] = 2
    Put32 $b 0x9C 0x1B0; $b[0xA0] = 1; $b[0xA1] = 1; $b[0xA2] = 1
    Put32 $b 0xA4 0x1C0; $b[0xA8] = 2
    for ($i = 0; $i -lt 4; $i++) { Put32 $b (0xAC + $i * 4) (0x100 + $i * 8); $b[0xBC + $i] = 1 }
    PutKeyFloat $b 0x100 1 0.5
    PutKeyFloat $b 0x108 2 1.5
    PutKeyFloat $b 0x110 3 2.5
    PutKeyFloat $b 0x118 4 3.5
    for ($i = 0; $i -lt 9; $i++) { PutKeyFloat $b (0x120 + $i * 8) ($i + 1) ([single]($i + 1)) }
    PutKeyFloat $b 0x168 10 7.5
    PutKeyFloat $b 0x170 11 1.25
    PutKeyFloat $b 0x178 12 2.25
    PutKeyFloat $b 0x180 13 3.25
    PutPos $b 0x188 14 1 2 3
    Put32 $b 0x198 0; Put32 $b 0x19C 0x7FFF
    Put32 $b 0x1A0 0; Put32 $b 0x1A4 31
    Put32 $b 0x1A8 5; Put32 $b 0x1AC 16
    PutScale $b 0x1B0 0 2 3 0
    PutAngle $b 0x1C0 0 30 0
    PutAngle $b 0x1CC 1 60 5
    return ,$b
}

$variantA = New-BeffVariantA
$p = [DqixBeffPreview]::Read($variantA, 'test_a.beff')
Assert 'variant A parses' ($p.Status -eq 'ok' -and $p.Variant -eq 'A' -and $p.Rows.Count -eq 30 -and $p.Records -eq 30)
Assert 'variant A note records the reference' ($p.Note -match 'ZevyaDev/dqix-decomp' -and $p.Note -match 'a106274e8358f70e2f37ddad5edafc97205ac1cf')
Assert 'variant A describe names the layout' ($p.Describe() -match 'BEFF variant A' -and $p.Describe() -match '30 row')
$row = Find-Row $p 'H0 track' '0' '0'
Assert 'H0 track row decodes key and float' ($null -ne $row -and $row[3] -eq '1' -and $row[4] -eq '0.5')
$row = Find-Row $p 'H1 A' '0' '0'
Assert 'H1 group A row decodes' ($null -ne $row -and $row[4] -eq '1')
$row = Find-Row $p 'H2 track' '0' '0'
Assert 'H2 row decodes' ($null -ne $row -and $row[4] -eq '7.5')
$row = Find-Row $p 'H3 position' '0' '0'
Assert 'H3 position row decodes' ($null -ne $row -and $row[4] -match 'x=1 y=2 z=3')
$row = Find-Row $p 'H4 settings' '-' '-'
Assert 'H4 settings row keeps raw bytes' ($null -ne $row -and $row[4] -match 'b0=100' -and $row[5] -match 'unknown_0_')
$row = Find-Row $p 'H5 settings' '-' '-'
Assert 'H5 settings row keeps raw bytes' ($null -ne $row -and $row[4] -match 'b0=40' -and $row[5] -match 'byte0 base lifetime')
$row = Find-Row $p 'H6 color' '0' '0'
Assert 'H6 color row decodes 5-5-5' ($null -ne $row -and $row[4] -eq 'r=31 g=31 b=31')
$row = Find-Row $p 'H6 alpha' '1' '1'
Assert 'H6 alpha row decodes' ($null -ne $row -and $row[4] -eq 'alpha=16')
$row = Find-Row $p 'H7 scale' '1' '0'
Assert 'H7 scale row decodes x/y/random' ($null -ne $row -and $row[4] -match 'x=4 y=5' -and $row[5] -match 'rand=10')
$row = Find-Row $p 'H8 angle' '0' '0'
Assert 'H8 angle row decodes' ($null -ne $row -and $row[4] -eq 'angle=45')
$row = Find-Row $p 'H0 root' '-' '-'
Assert 'H0 root row reports spawn count' ($null -ne $row -and $row[4] -match 'spawn=0')

$variantB = New-BeffVariantB
$p = [DqixBeffPreview]::Read($variantB, 'test_b.beff')
Assert 'variant B parses' ($p.Status -eq 'ok' -and $p.Variant -eq 'B' -and $p.Rows.Count -eq 30 -and $p.Records -eq 30)
Assert 'variant B note states ROM-only proof' ($p.Note -match 'Variant B is parsed from ROM bytes' -and $p.Note -match 'func_02055180 covers only header\[8\]=0xa8')
$row = Find-Row $p 'H7 settings' '-' '-'
Assert 'variant B H7 settings keep extra bytes' ($null -ne $row -and $row[4] -eq 'count=1 b5=1 b6=1')
$row = Find-Row $p 'H7 scale' '0' '0'
Assert 'variant B H7 scale row decodes' ($null -ne $row -and $row[4] -match 'x=2 y=3')
$row = Find-Row $p 'H8 settings' '-' '-'
Assert 'variant B H8 settings report count' ($null -ne $row -and $row[4] -eq 'count=2')
$row = Find-Row $p 'H8 angle' '0' '1'
Assert 'variant B H8 angle row decodes' ($null -ne $row -and $row[4] -eq 'angle=60' -and $row[5] -match 'rand=5')

# Named refusals for malformed or unproved bytes.
$p = [DqixBeffPreview]::Read($null, 'missing.beff')
Assert 'null bytes are refused' ($p.Status -eq 'refused' -and $p.Reason -match 'BEFF bytes are missing')
$p = [DqixBeffPreview]::Read((New-Buffer 8), 'short.beff')
Assert 'short member is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'shorter than the 36-byte header')

$bad = [byte[]]$variantA.Clone()
Put32 $bad 0 0x28
$p = [DqixBeffPreview]::Read($bad, 'bad_header.beff')
Assert 'changed header offset is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'header offsets are not the proved layout')

$bad = [byte[]]$variantA.Clone()
Put32 $bad 0x20 0xAC
$p = [DqixBeffPreview]::Read($bad, 'bad_variant.beff')
Assert 'unknown variant is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'variant not proved')

$bad = [byte[]]$variantA.Clone()
Put32 $bad 0x34 0x1F0
$p = [DqixBeffPreview]::Read($bad, 'bad_h1.beff')
Assert 'out-of-bounds H1 pointer is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'H1 group A track 0 records.*outside the member')

$bad = [byte[]]$variantA.Clone()
Put32 $bad 0x28 0x1F0
Put16 $bad 0x30 1
$p = [DqixBeffPreview]::Read($bad, 'bad_spawn.beff')
Assert 'out-of-bounds H0 spawn pointer is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'H0 spawn records.*outside the member')

$bad = [byte[]]$variantA.Clone()
Put32 $bad 0xAC 0x1F0
$p = [DqixBeffPreview]::Read($bad, 'bad_h8.beff')
Assert 'out-of-bounds H8 pointer is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'H8 angle track records.*outside the member')

$bad = [byte[]]$variantB.Clone()
$bad[0xA0] = 5
$p = [DqixBeffPreview]::Read($bad, 'bad_h7b.beff')
Assert 'out-of-bounds variant B H7 count is refused' ($p.Status -eq 'refused' -and $p.Reason -match 'H7 scale track 0 records.*outside the member')

# Headless panel: dynamic columns, controls, bitmap render, export and loose-file member path.
$panel = New-Object DqixBeffPreviewPanel
$shown = $panel.ShowBeff($variantA, 'test_a.beff')
Assert 'panel shows parsed rows' ($shown.Status -eq 'ok' -and $panel.RowCount -eq 30)
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'BeffPreviewGrid' -and [DqixBeffPreviewPanel]::MissingControls($report).Count -eq 0)
$bmp = $shown.RenderTableBitmap(640, 360, 100)
Assert 'panel preview renders a bitmap' ($null -ne $bmp -and $bmp.Width -eq 640 -and $bmp.Height -eq 360)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
Assert 'panel export writes a PNG' ((Test-Path -LiteralPath $export.PngPath) -and (![string]::IsNullOrEmpty($export.PngSHA256)))

# Typed CSV/JSON and raw export beside the existing PNG preview, each in its own folder.
$exportDir = Join-Path $run 'table-exports'
[void][IO.Directory]::CreateDirectory($exportDir)
$csvPath = $panel.ExportCsvTo((Join-Path $exportDir 'test_a.csv'))
$csvRows = @(Import-Csv -LiteralPath $csvPath)
Assert 'BEFF CSV writes one row per preview row' ($csvRows.Count -eq 30 -and $panel.RowCount -eq 30)
Assert 'BEFF CSV header keeps the six columns' ((@($csvRows[0].PSObject.Properties.Name) -join ',') -eq 'Section,Track,Index,Frame,Value,Detail')
$csvTrack = @($csvRows | Where-Object { $_.Section -eq 'H0 track' -and $_.Track -eq '0' -and $_.Index -eq '0' })[0]
Assert 'BEFF CSV keeps the decoded key and float' ($null -ne $csvTrack -and $csvTrack.Frame -eq '1' -and $csvTrack.Value -eq '0.5')
$jsonPath = $panel.ExportJsonTo((Join-Path $exportDir 'test_a.json'))
$json = [IO.File]::ReadAllText($jsonPath) | ConvertFrom-Json
Assert 'BEFF JSON has schema, typed fields and all rows' ($json.Schema -eq 'dqix-beff-table-v1' -and $json.Rows.Count -eq 30 -and @($json.Fields | Where-Object { $_.Name -eq 'Track' -and $_.Type -eq 'integer?' }).Count -eq 1)
$jsonTrack = @($json.Rows | Where-Object { $_.Section -eq 'H0 track' -and $_.Track -eq 0 -and $_.Index -eq 0 })[0]
Assert 'BEFF JSON Track and Index are integers and Value is text' ($null -ne $jsonTrack -and $jsonTrack.Track -is [int] -and $jsonTrack.Index -is [int] -and $jsonTrack.Value -eq '0.5')
$jsonSettings = @($json.Rows | Where-Object { $_.Section -eq 'H4 settings' })[0]
Assert 'BEFF JSON settings row uses null for missing integer columns' ($null -ne $jsonSettings -and $null -eq $jsonSettings.Track -and $null -eq $jsonSettings.Index -and $null -eq $jsonSettings.Frame)
$loose = Join-Path $run 'test_a.beff'
[IO.File]::WriteAllBytes($loose, $variantA)
$rawPath = $panel.ExportRawTo((Join-Path $exportDir 'test_a.beff'))
$rawBytes = [IO.File]::ReadAllBytes($rawPath)
Assert 'BEFF raw export is byte-identical to the source' ($rawBytes.Length -eq $variantA.Length -and (Get-FileHash -LiteralPath $rawPath -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-FileHash -LiteralPath $loose -Algorithm SHA256).Hash.ToLowerInvariant())
$csvButton = $panel.Controls.Find('BeffExportCsv', $true)[0]
$jsonButton = $panel.Controls.Find('BeffExportJson', $true)[0]
$rawButton = $panel.Controls.Find('BeffExportRaw', $true)[0]
Assert 'BEFF panel has enabled CSV, JSON and raw export buttons' ($null -ne $csvButton -and $csvButton.Enabled -and $null -ne $jsonButton -and $jsonButton.Enabled -and $null -ne $rawButton -and $rawButton.Enabled)
$refusedPanel = New-Object DqixBeffPreviewPanel
[void]$refusedPanel.ShowBeff((New-Object byte[] 8), 'short.beff')
Assert 'BEFF refused preview disables CSV/JSON but keeps raw' ((-not $refusedPanel.Controls.Find('BeffExportCsv', $true)[0].Enabled) -and (-not $refusedPanel.Controls.Find('BeffExportJson', $true)[0].Enabled) -and $refusedPanel.Controls.Find('BeffExportRaw', $true)[0].Enabled)

$loose = Join-Path $run 'test_a.beff'
[IO.File]::WriteAllBytes($loose, $variantA)
$loosePreview = $panel.ShowMember($loose, 'test_a.beff')
Assert 'panel ShowMember reads a loose BEFF file' ($loosePreview.Status -eq 'ok' -and $panel.RowCount -eq 30)
$missing = $panel.ShowMember((Join-Path $run 'missing.nsarc'), 'eb0400.chr!eb0400.beff')
Assert 'panel ShowMember names a missing archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing')

Write-Host ("BEFF preview checks passed: " + $script:passed)
exit 0
