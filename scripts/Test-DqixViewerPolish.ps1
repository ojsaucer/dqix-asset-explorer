# Synthetic checks for the D-priority viewer polish: font glyph atlas and character lookup,
# package member hierarchy and inspection, and the text viewer record detail pane. No ROM,
# prepared workspace or real game data is used.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with Windows PowerShell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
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
        Assert 'Font lookup names the atlas cell for the glyph' ($fontPanel.LookupInfoText -match 'atlas cell column 1, row 1')
        $fontPanel.SetLookup('0x42')
        Assert 'Font lookup accepts a hex key' ($fontPanel.LookupInfoText -match 'Glyph 1' -and $fontPanel.LookupInfoText -match 'key 42')
        Assert 'Hex key lookup reports its own atlas cell' ($fontPanel.LookupInfoText -match 'atlas cell column 2, row 1')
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
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\tests\qa\synthetic\pack.narc') -Destination (Join-Path $packageDir 'pack.narc')
    $packagePanel = [DqixPackagePanel]::new($packageDir)
    try {
        # The panel reads the package on a worker (aa79e18); pump the window messages until the
        # member list arrives, as the message loop does at run time.
        $packageWatch = [Diagnostics.Stopwatch]::StartNew()
        while ($packagePanel.MemberCount -lt 4 -and $packageWatch.ElapsedMilliseconds -lt 5000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
        Assert 'Package panel lists the synthetic NARC' ($packagePanel.PackageCount -eq 1 -and $packagePanel.MemberCount -eq 4)
        $packagePanel.SelectMember('unit.nsbmd')
        $details = $packagePanel.MemberDetailsText
        Assert 'Member inspection names the path, folder, sizes and offset' ($details -match 'Path: unit\.nsbmd' -and $details -match 'Folder: \(root\)' -and $details -match 'Stored: \d+ byte\(s\) at offset \d+' -and $details -match 'decoded: \d+ byte\(s\)')
        Assert 'Member inspection shows the first bytes' ($details -match 'First bytes: 42 4d 44 30')
        Assert 'Member inspection keeps a printable type stamp' ($details -match 'Compression / stamp: BMD0')
        $packagePanel.SelectMember('unit.nsbca')
        Assert 'Selecting another member updates the inspection' ($packagePanel.MemberDetailsText -match 'Path: unit\.nsbca' -and $packagePanel.MemberDetailsText -match 'First bytes: 42 43 41 30')
        Assert 'A binary first word is shown as stored, not control characters' ([DqixContainerView]::DisplayStamp([string]([char]4) + [char]0 + [char]0 + [char]0) -eq 'stored' -and [DqixContainerView]::DisplayStamp('BCA0') -eq 'BCA0')
    } finally { $packagePanel.Dispose() }
    # The root viewer attaches its member-open handler, and a nested container member reopens in the panel.
    $fixtureRoot = Join-Path $run 'fixture'
    [void][IO.Directory]::CreateDirectory($fixtureRoot)
    $png = Join-Path $fixtureRoot 'fixture-native.png'
    $image = New-Object Drawing.Bitmap 3, 1, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $image.SetPixel(0, 0, [Drawing.Color]::FromArgb(0, 0, 0, 0))
        $image.SetPixel(1, 0, [Drawing.Color]::FromArgb(255, 17, 99, 231))
        $image.SetPixel(2, 0, [Drawing.Color]::FromArgb(255, 1, 2, 3))
        $image.Save($png, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $image.Dispose() }
    $pixel = [DqixTextureCatalog]::Read($png)
    $asset = [pscustomobject]@{ AssetId = 'viewer-fixture'; Path = 'fixture-native.png'; ThumbnailPath = 'fixture-native.png'; SourceTexture = 'viewer-fixture'; Width = '3'; Height = '1'; Category = 'UI'; PixelHash = $pixel.Hash; OccurrenceCount = '1' }
    $occurrence = [pscustomobject]@{ AssetId = 'viewer-fixture'; CanonicalPath = 'fixture-native.png'; Source = 'fixture'; SourcePath = 'fixture-native.png'; SourceSHA256 = $pixel.Hash; Kind = 'tile'; SourceTexture = 'viewer-fixture'; Width = '3'; Height = '1'; PixelHash = $pixel.Hash }
    $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset), [Management.Automation.PSObject[]]@($occurrence), $fixtureRoot, [string[]]@())
    $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
    try {
        $viewer.SuppressErrorDialogs = $true
        $viewer.AttachPackages($packageDir)
        Assert 'The root viewer wires the package member-open handler' ($viewer.PackageView.MemberOpenHandler -ne $null)
        $nestedBytes = [IO.File]::ReadAllBytes((Join-Path $packageDir 'pack.narc'))
        $opened = $viewer.PackageView.MemberOpenHandler.Invoke(0, 'nested.narc', $nestedBytes)
        Assert 'A nested container member opens in the package panel from the handler' ($opened -match 'NARC container' -and $viewer.PackageView.MemberCount -eq 4 -and $viewer.PackageView.SelectedContainer.Kind -eq 'NARC')

        # Ctrl+F targets the search box the section on screen shows, not a hidden shared box.
        $viewer.ShowInTaskbar = $false
        $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $viewer.Location = New-Object Drawing.Point(-32000, -32000)
        $viewer.Show()
        [Windows.Forms.Application]::DoEvents()
        try {
            $viewer.NavigateTo('Text'); [Windows.Forms.Application]::DoEvents()
            Assert 'Ctrl+F on the Text section finds its own search box' ($viewer.FocusSearchForActiveSection() -and $viewer.TextBrowser.Controls.Find('TextSearch', $true)[0].Focused)
            # PowerShell cannot pass a by-ref Message through reflection, so a tiny helper presses the key.
            if ($null -eq ('Q3KeyProbe' -as [type])) {
                Add-Type -TypeDefinition 'public static class Q3KeyProbe { public static bool Press(System.Windows.Forms.Form form, System.Windows.Forms.Keys key) { System.Windows.Forms.Message m = new System.Windows.Forms.Message(); System.Reflection.MethodInfo method = typeof(System.Windows.Forms.Form).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); return (bool)method.Invoke(form, new object[] { m, key }); } }' -ReferencedAssemblies System.Windows.Forms
            }
            $viewer.NavigateTo('Textures'); [Windows.Forms.Application]::DoEvents()
            $handled = [Q3KeyProbe]::Press($viewer, ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::F))
            $viewer.NavigateTo('Text'); [Windows.Forms.Application]::DoEvents()
            $null = [Q3KeyProbe]::Press($viewer, ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::F))
            Assert 'The Ctrl+F key message reaches the Text search box' ($handled -eq $true -and $viewer.TextBrowser.Controls.Find('TextSearch', $true)[0].Focused)
            $viewer.NavigateTo('Audio'); [Windows.Forms.Application]::DoEvents()
            Assert 'Ctrl+F reports no search box on a section without one' (-not $viewer.FocusSearchForActiveSection())
            $viewer.NavigateTo('Textures'); [Windows.Forms.Application]::DoEvents()
            Assert 'Ctrl+F on Textures focuses the shared search box' ($viewer.FocusSearchForActiveSection() -and $viewer.Controls.Find('Search', $true)[0].Focused)
        } finally { $viewer.Close() }
    } finally { $viewer.Dispose() }

    # 3. Text: the record detail pane, search/filter composition, readable detail and control report.
    $textDir = Join-Path $run 'text-fixture'
    [void][IO.Directory]::CreateDirectory($textDir)
    $body = [Text.Encoding]::ASCII.GetBytes("Hello`0World`0")
    $tableBytes = New-Object byte[] (0x20 + $body.Length)
    Put-U32 $tableBytes 0 1; Put-U32 $tableBytes 4 0x20; Put-U32 $tableBytes 8 $body.Length; Put-U32 $tableBytes 12 2
    Put-U16 $tableBytes 0x10 1; $tableBytes[0x12] = 1; $tableBytes[0x13] = 0; Put-U32 $tableBytes 0x14 0
    $body.CopyTo($tableBytes, 0x20)
    [IO.File]::WriteAllBytes((Join-Path $textDir 'str_fixture.bin'), $tableBytes)
    $textPanel = [DqixTextBrowser]::new()
    try {
        $form = New-Object Windows.Forms.Form
        $form.Controls.Add($textPanel)
        $null = $form.Handle
        try {
            $textPanel.LoadFromDirectory($textDir)
            $textPanel.SelectTable('str_fixture.bin')
            $detail = $textPanel.Controls.Find('TextRecordDetail', $true)[0]
            $filter = $textPanel.Controls.Find('TextFilter', $true)[0]
            $sort = $textPanel.Controls.Find('TextSort', $true)[0]
            $records = $textPanel.Controls.Find('TextRecords', $true)[0]
            Assert 'Text viewer has a record detail pane' ($detail.Multiline -and $detail.ReadOnly)
            $missing = @([DqixTextBrowser]::MissingTextControls($textPanel.TextControlReport()))
            Assert 'Text control report lists every required control' ($missing.Count -eq 0)
            $records.SelectedIndex = 0
            Assert 'Record detail shows the table, evidence and readable text' (($textPanel.RecordDetailText -match 'Table: str_fixture\.bin') -and ($textPanel.RecordDetailText -match 'Evidence: string start; ASCII \(proven\)') -and ($textPanel.RecordDetailText -match '(?s)Text:\r?\nHello') -and $textPanel.ShownCount -eq 1)
            $filter.SelectedIndex = 2
            Assert 'Plain strings filter hides instruction rows' ($textPanel.ShownCount -eq 0)
            $filter.SelectedIndex = 1
            Assert 'Switching to instruction only after a filter restores matching rows' ($textPanel.ShownCount -eq 1)
            $textPanel.SearchText = 'Hello'
            Assert 'Search finds the known string' ($textPanel.ShownCount -eq 1)
            $filter.SelectedIndex = 2
            Assert 'Search obeys the active plain-strings filter' ($textPanel.ShownCount -eq 0)
            $filter.SelectedIndex = 0
            Assert 'Switching back to all rows restores the search hit' ($textPanel.ShownCount -eq 1)
            $sort.SelectedIndex = 2
            Assert 'Sorting keeps the search hit visible' ($textPanel.ShownCount -eq 1)
            $sort.SelectedIndex = 0
            $textPanel.SearchText = ''
            Assert 'Clearing search restores the selected table' ($textPanel.SelectedTableName -eq 'str_fixture.bin' -and $textPanel.ShownCount -eq 1)

            # Loose table export still writes UTF-8, JSON and CSV.
            $looseOut = Join-Path $run 'text-loose-export'
            $looseResult = $textPanel.ExportTableTo($looseOut)
            Assert 'A loose text table export writes its three files' ($looseResult -match 'UTF-8 text, JSON and CSV' -and (Test-Path -LiteralPath (Join-Path $looseOut 'str_fixture.txt')) -and (Test-Path -LiteralPath (Join-Path $looseOut 'str_fixture.json')) -and (Test-Path -LiteralPath (Join-Path $looseOut 'str_fixture.csv')))
            Assert 'A loose text table export keeps the readable string' ((Get-Content -LiteralPath (Join-Path $looseOut 'str_fixture.json') -Raw) -match 'Hello')

            # A packaged table has no file path of its own; the export uses the parsed table. The
            # package is a real NARC so the real archive reader serves the worker thread.
            $memberBody = [Text.Encoding]::ASCII.GetBytes("Pack`0Text`0")
            $memberTable = New-Object byte[] (0x20 + $memberBody.Length)
            Put-U32 $memberTable 0 1; Put-U32 $memberTable 4 0x20; Put-U32 $memberTable 8 $memberBody.Length; Put-U32 $memberTable 12 2
            Put-U16 $memberTable 0x10 1; $memberTable[0x12] = 1; $memberTable[0x13] = 0; Put-U32 $memberTable 0x14 0
            $memberBody.CopyTo($memberTable, 0x20)
            $name = 'str_member.bin'
            $nameTable = [Collections.Generic.List[byte]]::new()
            $nameTable.Add([byte]$name.Length); foreach ($c in $name.ToCharArray()) { $nameTable.Add([byte][char]$c) }
            $nameTable.Add(0); while (($nameTable.Count % 4) -ne 0) { $nameTable.Add(0) }
            $btaf = 12 + 8; $btnf = 16 + $nameTable.Count
            $narc = New-Object byte[] (16 + $btaf + $btnf + 8 + $memberTable.Length)
            [Text.Encoding]::ASCII.GetBytes('NARC').CopyTo($narc, 0); Put-U16 $narc 4 0xFFFE; Put-U16 $narc 6 0x100; Put-U32 $narc 8 $narc.Length; Put-U16 $narc 0x0C 16; Put-U16 $narc 0x0E 3
            [Text.Encoding]::ASCII.GetBytes('BTAF').CopyTo($narc, 16); Put-U32 $narc 20 $btaf; Put-U16 $narc 24 1; Put-U32 $narc 28 0; Put-U32 $narc 32 $memberTable.Length
            $nameBlock = 16 + $btaf
            [Text.Encoding]::ASCII.GetBytes('BTNF').CopyTo($narc, $nameBlock); Put-U32 $narc ($nameBlock + 4) $btnf; Put-U32 $narc ($nameBlock + 8) 8; Put-U16 $narc ($nameBlock + 14) 1
            [Array]::Copy($nameTable.ToArray(), 0, $narc, $nameBlock + 16, $nameTable.Count)
            $streamAt = $nameBlock + $btnf
            [Text.Encoding]::ASCII.GetBytes('GMIF').CopyTo($narc, $streamAt); Put-U32 $narc ($streamAt + 4) (8 + $memberTable.Length)
            $memberTable.CopyTo($narc, $streamAt + 8)
            $memberPackage = Join-Path $textDir 'memberpack.narc'
            [IO.File]::WriteAllBytes($memberPackage, $narc)
            Assert 'The member package lists the text member' ((@([DqixArchiveMemberActions]::Members($memberPackage) | ForEach-Object { $_.Path }) -contains 'str_member.bin'))
            $member = [DqixCatalogMember]::new()
            $member.PackageRelative = 'memberpack.narc'; $member.PackageFullPath = $memberPackage; $member.MemberPath = 'str_member.bin'; $member.Family = 'text'
            $members = New-Object 'System.Collections.Generic.List[DqixCatalogMember]'
            $members.Add($member)
            $readerType = [Func[string, System.Collections.Generic.List[DqixArchiveMemberView]]]
            $reader = [Delegate]::CreateDelegate($readerType, [DqixArchiveMemberActions].GetMethod('Members'))
            $textPanel.LoadTextMembers($members, $reader)
            $memberWatch = [Diagnostics.Stopwatch]::StartNew()
            while ($textPanel.MemberTableCount -eq 0 -and $memberWatch.ElapsedMilliseconds -lt 5000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
            Assert 'A packaged text member is parsed and listed' ($textPanel.MemberTableCount -eq 1)
            $textPanel.SelectTable($textPanel.MemberTableName(0))
            Assert 'The packaged table shows its own string' ($textPanel.SelectedTableName -match 'str_member\.bin' -and $textPanel.ShownCount -ge 1)
            $packOut = Join-Path $run 'text-packaged-export'
            $packResult = $textPanel.ExportTableTo($packOut)
            Assert 'A packaged text table export writes UTF-8, JSON and CSV' ($packResult -match 'UTF-8 text, JSON and CSV' -and (Test-Path -LiteralPath (Join-Path $packOut 'str_member.txt')) -and (Test-Path -LiteralPath (Join-Path $packOut 'str_member.json')) -and (Test-Path -LiteralPath (Join-Path $packOut 'str_member.csv')))
            Assert 'The packaged export carries the member text, not an error' ((Get-Content -LiteralPath (Join-Path $packOut 'str_member.txt') -Raw) -match 'Pack' -and (Get-Content -LiteralPath (Join-Path $packOut 'str_member.json') -Raw) -match 'Text')
        } finally { $form.Dispose() }
    } finally { $textPanel.Dispose() }

    # 3b. Text empty states name what was looked for and where.
    $emptyTextDir = Join-Path $run 'text-empty'
    [void][IO.Directory]::CreateDirectory($emptyTextDir)
    $emptyPanel = [DqixTextBrowser]::new()
    try {
        $emptyPanel.LoadFromDirectory($emptyTextDir)
        Assert 'An empty Text scan says no tables were found and names the folder' ($emptyPanel.StatusText -match 'no str_\*\.bin or \*\.mes text tables were found' -and $emptyPanel.StatusText -match 'text-empty')
        [IO.File]::WriteAllText((Join-Path $emptyTextDir 'str_bad.bin'), 'not a table')
        $emptyPanel.LoadFromDirectory($emptyTextDir)
        Assert 'A scan with only refused candidates says they were refused' ($emptyPanel.StatusText -match 'no readable text table' -and $emptyPanel.StatusText -match '1 candidate file\(s\) were refused')
    } finally { $emptyPanel.Dispose() }

    Write-Output ('PASS: ' + $checks.Count + ' viewer polish checks passed, 0 failed.')
    exit 0
}
finally {
    if (Test-Path -LiteralPath $run) { try { Remove-Item -LiteralPath $run -Recurse -Force } catch { } }
}
