# Synthetic checks for the D-priority viewer polish: font glyph atlas and character lookup,
# package member hierarchy and inspection, and the text viewer record detail pane. No ROM,
# prepared workspace or real game data is used.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-viewer-polish-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixGameFontPanel' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (!$Value) { throw ('FAIL: ' + $Name) }
}
function Put-U16([byte[]]$Bytes, [int]$At, [int]$Value) { $Bytes[$At] = $Value -band 0xFF; $Bytes[$At + 1] = ($Value -shr 8) -band 0xFF }
function Put-U32([byte[]]$Bytes, [int]$At, [long]$Value) {
    $Bytes[$At] = $Value -band 0xFF; $Bytes[$At + 1] = ($Value -shr 8) -band 0xFF
    $Bytes[$At + 2] = ($Value -shr 16) -band 0xFF; $Bytes[$At + 3] = ($Value -shr 24) -band 0xFF
}

try {
    # 1. Font: two ASCII glyphs, 3x4 pixels each, in a 16-bit-wide sheet.
    $fi = New-Object byte[] 44
    [Text.Encoding]::ASCII.GetBytes('1.1').CopyTo($fi, 0)
    Put-U32 $fi 4 2; Put-U32 $fi 8 0; Put-U32 $fi 12 24; Put-U32 $fi 16 24; Put-U32 $fi 20 40
    Put-U32 $fi 24 40; $fi[28] = 3; $fi[29] = 1; Put-U16 $fi 30 0
    Put-U32 $fi 32 42; $fi[36] = 3; $fi[37] = 1; Put-U16 $fi 38 4
    $fi[40] = 0x41; $fi[41] = 0; $fi[42] = 0x42; $fi[43] = 0
    $fd = New-Object byte[] 24
    [Text.Encoding]::ASCII.GetBytes('1.0').CopyTo($fd, 0)
    Put-U16 $fd 4 16; Put-U16 $fd 6 4; Put-U32 $fd 8 8; Put-U32 $fd 12 16
    foreach ($pair in @(@(16, 0xF0), @(18, 0xF0), @(20, 0xF0), @(22, 0x00))) { $fd[$pair[0]] = $pair[1]; $fd[$pair[0] + 1] = 0 }
    $font = [DqixGameFont]::Parse($fi, $fd, 's7')
    Assert 'Synthetic font decodes two ASCII glyphs' ($font.GlyphCount -eq 2 -and $font.AsciiGlyphCount -eq 2 -and $font.CellHeight -eq 4)
    $atlas = $font.RenderAtlas(2)
    try {
        Assert 'Glyph atlas covers every glyph in a grid' ($null -ne $atlas -and $atlas.Width -eq 10 -and $atlas.Height -eq 6)
        Assert 'Glyph atlas carries ink' ($atlas.GetPixel(1, 1).R -lt 128 -and $atlas.GetPixel(2, 1).R -lt 128)
    } finally { if ($atlas -ne $null) { $atlas.Dispose() } }
    Assert 'Character lookup finds A and B by character and by hex key' ($font.Find('A').Index -eq 0 -and $font.Find('B').Index -eq 1 -and $font.FindByKey([byte[]]@(0x42)).Index -eq 1)

    $pack = Join-Path $run 'UNPACKED\data\data\pack_lv5'
    [void][IO.Directory]::CreateDirectory($pack)
    [IO.File]::WriteAllBytes((Join-Path $pack 'fi_s7.bin'), $fi)
    [IO.File]::WriteAllBytes((Join-Path $pack 'fd_s7.bin'), $fd)
    $fontPanel = [DqixGameFontPanel]::new($run)
    try {
        Assert 'Font panel loads the synthetic bank' ($fontPanel.BankCount -eq 1 -and $fontPanel.GlyphCount -eq 2)
        $fontPanel.SetLookup('A')
        Assert 'Font lookup names the glyph for a character' ($fontPanel.LookupInfoText -match 'Glyph 0' -and $fontPanel.LookupInfoText -match 'ASCII')
        $fontPanel.SetLookup('0x42')
        Assert 'Font lookup accepts a hex key' ($fontPanel.LookupInfoText -match 'Glyph 1' -and $fontPanel.LookupInfoText -match 'key 42')
        $fontPanel.SetLookup('Z')
        Assert 'Font lookup reports a missing glyph' ($fontPanel.LookupInfoText -match 'No glyph')
        $fontPanel.SetAtlas($true)
        Assert 'Font atlas toggle draws the atlas' ($fontPanel.AtlasVisible -and $fontPanel.PreviewImage -ne $null -and $fontPanel.PreviewImage.Width -eq 80 -and $fontPanel.PreviewImage.Height -eq 6)
        $fontPanel.SetAtlas($false)
        Assert 'Font atlas toggle returns to the text preview' (-not $fontPanel.AtlasVisible -and $fontPanel.PreviewImage.Width -ge 1 -and $fontPanel.PreviewImage.Height -eq 4)
    } finally { $fontPanel.Dispose() }

    # 2. Package: the synthetic NARC with four members.
    $packageDir = Join-Path $run 'packages'
    [void][IO.Directory]::CreateDirectory($packageDir)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'tests\qa\synthetic\pack.narc') -Destination (Join-Path $packageDir 'pack.narc')
    $packagePanel = [DqixPackagePanel]::new($packageDir)
    try {
        Assert 'Package panel lists the synthetic NARC' ($packagePanel.PackageCount -eq 1 -and $packagePanel.MemberCount -eq 4)
        $packagePanel.SelectMember('unit.nsbmd')
        $details = $packagePanel.MemberDetailsText
        Assert 'Member inspection names the path, folder, sizes and offset' ($details -match 'Path: unit\.nsbmd' -and $details -match 'Folder: \(root\)' -and $details -match 'Stored: \d+ byte\(s\) at offset \d+' -and $details -match 'decoded: \d+ byte\(s\)')
        Assert 'Member inspection shows the first bytes' ($details -match 'First bytes: 42 4d 44 30')
        $packagePanel.SelectMember('unit.nsbca')
        Assert 'Selecting another member updates the inspection' ($packagePanel.MemberDetailsText -match 'Path: unit\.nsbca' -and $packagePanel.MemberDetailsText -match 'First bytes: 42 43 41 30')
    } finally { $packagePanel.Dispose() }

    # 3. Text: the record detail pane and control report.
    $textPanel = [DqixTextBrowser]::new()
    try {
        $detail = $textPanel.Controls.Find('TextRecordDetail', $true)
        Assert 'Text viewer has a record detail pane' ($detail.Length -eq 1 -and $detail[0].Multiline -and $detail[0].ReadOnly)
        $missing = @([DqixTextBrowser]::MissingTextControls($textPanel.TextControlReport()))
        Assert 'Text control report lists every required control' ($missing.Count -eq 0)
    } finally { $textPanel.Dispose() }

    Write-Output ('PASS: ' + $checks.Count + ' viewer polish checks passed, 0 failed.')
    exit 0
}
finally {
    if (Test-Path -LiteralPath $run) { try { Remove-Item -LiteralPath $run -Recurse -Force } catch { } }
}
