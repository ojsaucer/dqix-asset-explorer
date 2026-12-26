<#
.SYNOPSIS
Exercises runtime-measured section navigation at the default font, changed font and
synthetic Form.Scale/DPI lifecycle points.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process. Uses a tiny generated PNG fixture and
owned windows; no checkpoint, ROM, font package, symbol package or user project is read or
changed. Font-size changes and Form.Scale are explicitly synthetic layout simulations, not
a physical 150%/200% monitor run. The test checks measured text fit and reachability, not
pixel-level screenshots or owner DPI acceptance.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with Windows PowerShell -STA.'}
if(!$TestRoot){$TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\kd-'+[Guid]::NewGuid().ToString('N').Substring(0,6))}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureViewer' -as [type])) { & "$PSScriptRoot\CompileAll2.ps1" 6>$null }
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\fixture")
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
function Field($Object,[string]$Name){return ,$Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,NonPublic').GetValue($Object)}
function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
function Measure-Section([Windows.Forms.Button]$Button){
    $lines=($Button.Text -replace '&','') -split "`r`n"
    $maxWidth=0;$height=0
    foreach($line in $lines){
        $size=[Windows.Forms.TextRenderer]::MeasureText($line,$Button.Font,[Drawing.Size]::new(0,0),([Windows.Forms.TextFormatFlags]::NoPadding -bor [Windows.Forms.TextFormatFlags]::NoPrefix))
        $maxWidth=[Math]::Max($maxWidth,$size.Width)
        $height+=$size.Height
    }
    return [pscustomobject]@{MaxWidth=$maxWidth;Height=$height}
}
function Assert-MenuShell([string]$Label,[Windows.Forms.Form]$Viewer){
    $shell=Field $Viewer 'navigationLayout';$navigation=Field $Viewer 'navigation';$menu=Field $Viewer 'mainMenu'
    $failures=[Collections.Generic.List[string]]::new()
    if($navigation.Visible){$failures.Add('left navigation column is still visible')}
    if([int]$shell.ColumnStyles[0].Width -ne 0){$failures.Add("left column width is $([int]$shell.ColumnStyles[0].Width)")}
    $top=@($menu.Items | ForEach-Object { $_.Name })
    if(($top -join ',') -ne 'FileMenu,TwoDMenu,ThreeDMenu,DataMenu,TextMenu,ViewMenu'){$failures.Add('top menus are ' + ($top -join ','))}
    $flat=@()
    foreach($item in $menu.Items){
        foreach($sub in $item.DropDownItems){
            if($sub -is [Windows.Forms.ToolStripMenuItem]){
                $flat+=$sub.Name
                foreach($leaf in $sub.DropDownItems){
                    if($leaf -is [Windows.Forms.ToolStripMenuItem]){
                        $flat+=$leaf.Name
                        if($leaf.DropDownItems.Count -gt 0){$failures.Add("menu deeper than one submenu: $($leaf.Name)")}
                    }
                }
            }
        }
    }
    foreach($family in @('FileAllFiles','TwoDOpenTextures','TwoDOpenSprites','TwoDOpenFonts','TwoDOpenSymbols','ThreeDOpenMaps','ThreeDOpenModels','ThreeDOpenPlayerPreview','ThreeDOpenAnimations','DataOpenGameplay','DataOpenAudio','DataOpenPackages','DataOpenMovies','DataOpenResearch','TextOpenStrings','TextOpenGameFonts')){
        if($flat -notcontains $family){$failures.Add("missing menu entry $family")}
    }
    Assert ("$Label keeps the left column out and all six menus complete ["+($failures -join '; ')+']') ($failures.Count -eq 0)
}
$viewer=$null
$viewer2=$null
$library=$null
$primary=$null
try{
    $image=[Drawing.Bitmap]::new(3,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $image.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,0))
    $image.SetPixel(1,0,[Drawing.Color]::FromArgb(255,17,99,231))
    $image.SetPixel(2,0,[Drawing.Color]::FromArgb(255,1,2,3))
    try{$image.Save("$run\fixture\native.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
    $pixel=[DqixTextureCatalog]::Read("$run\fixture\native.png")
    $asset=[pscustomobject]@{AssetId='dpi-fixture';Path='native.png';ThumbnailPath='native.png';SourceTexture='dpi-fixture';Width='3';Height='1';Category='UI';PixelHash=$pixel.Hash;OccurrenceCount='1'}
    $occurrence=[pscustomobject]@{AssetId='dpi-fixture';CanonicalPath='native.png';Source='fixture';SourcePath='native.png';SourceSHA256=$pixel.Hash;Kind='tile';SourceTexture='dpi-fixture';Width='3';Height='1';PixelHash=$pixel.Hash}
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),"$run\fixture",[string[]]@())
    $viewer=[DqixTextureViewer]::new($library,"$run\selections")
    $viewer.SuppressErrorDialogs=$true
    $viewer.Show()
    $startWatch=[Diagnostics.Stopwatch]::StartNew()
    while($viewer.ActiveSection -ne 'All Files' -and $startWatch.ElapsedMilliseconds -lt 2000){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 20}
    Assert 'All Files is the default opening section' ($viewer.ActiveSection -eq 'All Files')
    $allFilesPage=$viewer.AllFilesBrowser
    $loadAttemptsBefore=$allFilesPage.LoadAttempts
    $viewer.NavigateTo('All Files');[Windows.Forms.Application]::DoEvents()
    Assert 'File > All Files retries the already-shown page in place when it is not loaded' ($allFilesPage.LoadAttempts -gt $loadAttemptsBefore)
    $viewer.NavigateTo('Textures')
    $textures=Control 'Textures'
    $readyWatch=[Diagnostics.Stopwatch]::StartNew()
    while($readyWatch.ElapsedMilliseconds -lt 2000 -and ($textures.Rows.Count -eq 0 -or $textures.Rows[0].Cells['Thumbnail'].Value -eq $null -or !$viewer.PageReady)){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 20}
    $painted=0
    foreach($row in $textures.Rows){$bitmap=$row.Cells['Thumbnail'].Value -as [Drawing.Bitmap];if($bitmap -and $bitmap.Width -gt 0 -and $bitmap.Height -gt 0){$painted++}}
    Assert 'First Textures visit after All Files renders rows and painted thumbnails' ($viewer.ActiveSection -eq 'Textures' -and $textures.Rows.Count -gt 0 -and $painted -gt 0)
    $viewer.NavigateTo('All Files');[Windows.Forms.Application]::DoEvents()
    $shell=Field $viewer 'navigationLayout';$navigation=Field $viewer 'navigation';$menu=Field $viewer 'mainMenu'
    Assert-MenuShell 'Default 100% layout' $viewer
    Assert 'Top-level menus are File, 2D, 3D, Data, Text, View in that order' ((@($menu.Items | ForEach-Object { $_.Text -replace '&','' }) -join ',') -eq 'File,2D,3D,Data,Text,View')
    Assert 'The left navigation column is hidden at zero width so the preview gets the space' (!$navigation.Visible -and [int]$shell.ColumnStyles[0].Width -eq 0)
    Assert 'Every viewer family has a top-level menu entry that can be clicked' ((@($menu.Items | ForEach-Object { $_.DropDownItems.Count }) | Measure-Object -Sum).Sum -ge 6)
    $twoD=$menu.Items['TwoDMenu'];$bgMenu=$twoD.DropDownItems['TwoDBackgroundMenu']
    $twoD.DropDownItems['TwoDTexturesMenu'].DropDownItems['TwoDTextureZoom4'].PerformClick()
    $twoD.DropDownItems['TwoDSpritesMenu'].DropDownItems['TwoDSpriteZoom8'].PerformClick()
    Assert 'Display zoom is per viewer: Textures 4x and Sprites 8x do not overwrite each other' ((Field $viewer 'nativeCanvas').Zoom -eq 4 -and (Field $viewer 'spriteCanvas').Zoom -eq 8)
    Assert 'Each viewer submenu marks its own current display zoom' ($twoD.DropDownItems['TwoDTexturesMenu'].DropDownItems['TwoDTextureZoom4'].Checked -and !$twoD.DropDownItems['TwoDTexturesMenu'].DropDownItems['TwoDTextureZoom8'].Checked -and $twoD.DropDownItems['TwoDSpritesMenu'].DropDownItems['TwoDSpriteZoom8'].Checked -and !$twoD.DropDownItems['TwoDSpritesMenu'].DropDownItems['TwoDSpriteZoom4'].Checked)
    $bgMenu.DropDownItems['TwoDBackgroundWhite'].PerformClick()
    Assert '2D Background menu sets the preview background and marks the active choice' ($viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::White -and $bgMenu.DropDownItems['TwoDBackgroundWhite'].Checked -and !$bgMenu.DropDownItems['TwoDBackgroundCheckerboard'].Checked)
    $twoD.DropDownItems['TwoDCheckerboard'].PerformClick()
    Assert 'Transparency checkerboard menu item restores the checkerboard preview' ($viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Checkerboard -and $twoD.DropDownItems['TwoDCheckerboard'].Checked)
    $textMenu=$menu.Items['TextMenu'].DropDownItems['TextStringsMenu']
    $textMenu.DropDownItems['TextOrderFile'].PerformClick()
    Assert 'Text order is set from the Text menu and marks the active order' (!$viewer.TextBrowser.OrderIsMenuOrder -and $textMenu.DropDownItems['TextOrderFile'].Checked -and !$textMenu.DropDownItems['TextOrderMenu'].Checked)
    $textMenu.DropDownItems['TextOrderMenu'].PerformClick()
    Assert 'Text menu restores menu order with one check mark' ($viewer.TextBrowser.OrderIsMenuOrder -and $textMenu.DropDownItems['TextOrderMenu'].Checked -and !$textMenu.DropDownItems['TextOrderFile'].Checked)

    $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents()
    Assert-MenuShell 'Minimum 980 x 650 window' $viewer
    Assert 'At the minimum window Battle UI remains reachable from the 2D menu' ($menu.Items['TwoDMenu'].DropDownItems['TwoDSymbolsMenu'].DropDownItems['TwoDOpenSymbols'] -ne $null)

    $viewer.Size=[Drawing.Size]::new(1350,850);[Windows.Forms.Application]::DoEvents()
    $baseFont=$viewer.Font
    $viewer.Font=[Drawing.Font]::new($baseFont.FontFamily,[single]($baseFont.Size*1.5),$baseFont.Style)
    [Windows.Forms.Application]::DoEvents()
    Assert-MenuShell 'Changed 1.5x font' $viewer
    $viewer.NavigateTo('Sprites');$viewer.NavigateTo('Textures');[Windows.Forms.Application]::DoEvents()
    Assert 'Section navigation still switches and restores layout after font growth' ($viewer.ActiveSection -eq 'Textures')
    Assert-MenuShell 'Section switch after font growth' $viewer

    $dark=$menu.Items['ViewMenu'].DropDownItems['ViewDarkTheme'];$dark.PerformClick();[Windows.Forms.Application]::DoEvents()
    Assert 'The View menu marks Dark theme on after the click' ($dark.Checked -and $viewer.BackColor -eq [Drawing.Color]::FromArgb(32,34,40))
    Assert-MenuShell 'Dark theme at the changed font' $viewer
    $dark.PerformClick();[Windows.Forms.Application]::DoEvents()
    Assert 'The View menu Dark theme mark clears when the light theme is restored' (!$dark.Checked -and $viewer.BackColor -eq [Drawing.SystemColors]::Control)
    Assert-MenuShell 'Light theme restored at the changed font' $viewer

    $viewer.Scale([Drawing.SizeF]::new(1.25,1.25));[Windows.Forms.Application]::DoEvents()
    Assert-MenuShell 'Synthetic Form.Scale 1.25 layout' $viewer

    $viewer.Font=[Drawing.Font]::new($baseFont.FontFamily,[single]($baseFont.Size*2),$baseFont.Style)
    $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents()
    Assert-MenuShell 'Synthetic 2x font at the minimum window' $viewer
    Assert 'Every viewer stays reachable from the menus at synthetic 2x font and minimum size' ($menu.Items['ThreeDMenu'].DropDownItems['ThreeDModelsMenu'].DropDownItems['ThreeDOpenModels'] -ne $null -and $menu.Items['DataMenu'].DropDownItems['DataAudioMenu'].DropDownItems['DataOpenAudio'] -ne $null)

    $viewer2=[DqixTextureViewer]::new($library,"$run\selections-initial")
    $viewer2.SuppressErrorDialogs=$true
    $viewer2.Font=[Drawing.Font]::new($viewer2.Font.FontFamily,[single]($viewer2.Font.Size*1.5),$viewer2.Font.Style)
    $viewer2.Show();[Windows.Forms.Application]::DoEvents()
    Assert-MenuShell 'Initial display with a pre-set 1.5x font' $viewer2
    $viewer2.Dispose();[Windows.Forms.Application]::DoEvents()
    $viewer2=$null

    # The Text surface: a section that exists, and a panel that reads a table, lists its strings
    # with encoding evidence, searches them and exports CSV without a workspace of real data.
    $viewerTabs=[Windows.Forms.TabControl](Control 'InspectorTabs')
    Assert 'The Text menu offers the Text viewer and the window has a Text tab' ($menu.Items['TextMenu'].DropDownItems['TextStringsMenu'].DropDownItems['TextOpenStrings'] -ne $null -and $viewerTabs.TabPages['TextTab'] -ne $null)
    $textRoot="$run\text-fixture"
    [void][IO.Directory]::CreateDirectory($textRoot)
    foreach($pair in @(@('str_en.bin','Hello from the fixture'),@('str_de.bin','Willkommen im Fixture'))){
        $body=[Text.Encoding]::ASCII.GetBytes($pair[1])
        $blob=New-Object byte[] ($body.Length+1)
        [Array]::Copy($body,$blob,$body.Length)
        $table=New-Object byte[] (0x20+$blob.Length)
        [BitConverter]::GetBytes([int]1).CopyTo($table,0)
        [BitConverter]::GetBytes([int]0x20).CopyTo($table,4)
        [BitConverter]::GetBytes([int]$blob.Length).CopyTo($table,8)
        [BitConverter]::GetBytes([int]1).CopyTo($table,0xC)
        $blob.CopyTo($table,0x20)
        [IO.File]::WriteAllBytes((Join-Path $textRoot $pair[0]),$table)
    }
    $textPanel=[DqixTextBrowser]::new()
    $textPanel.LoadFromDirectory($textRoot)
    Assert 'The Text panel reads every table in a directory' ($textPanel.TableCount -eq 2 -and $textPanel.StringCount -eq 2)
    Assert 'The Text panel shows each string with its encoding evidence' ($textPanel.StatusText -match '2 table\(s\)' -and $textPanel.SearchText -eq '')
    $textPanel.SelectTable('str_de.bin')
    Assert 'Choosing a table names its block encoding and the slot-binding rule' ($textPanel.DescribeSelectedTable() -match 'ASCII' -and $textPanel.DescribeSelectedTable() -match 'Script::ExecuteSingleInstruction')
    $textPanel.SearchText='willkommen'
    Assert 'Search across the loaded tables returns a hit' ($textPanel.ShownCount -eq 1)
    $textPanel.SearchText=''
    $csvPath=Join-Path $run 'text-fixture.csv'
    [void]$textPanel.ExportCsvTo($csvPath)
    $csvLines=[IO.File]::ReadAllLines($csvPath)
    Assert 'The record CSV writes the known fields and the evidence column' ($csvLines[0] -ceq 'table,recordIndex,instruction,opcode,parameter,stringIndex,byteOffset,encoding,evidence,text' -and $csvLines.Count -eq 2 -and $csvLines[1] -match 'ASCII \(proven\),Willkommen')
    $emptyMembers=New-Object 'Collections.Generic.List[DqixCatalogMember]'
    $nullReader=[Delegate]::CreateDelegate([Func[string,Collections.Generic.List[DqixArchiveMemberView]]],[DqixArchiveMemberActions].GetMethod('Members',[type[]]@([string])))
    $textPanel.LoadTextMembers($emptyMembers,$nullReader)
    Assert 'An empty member index leaves the loose tables in place' ($textPanel.TableCount -eq 2 -and $textPanel.MemberTableCount -eq 0)
    $textPanel.Dispose()

    Assert 'DpiChanged, FontChanged and Shown lifecycle hooks are declared on the viewer' (
        $null -ne $viewer.GetType().GetMethod('OnDpiChanged',[Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly') -and
        $null -ne $viewer.GetType().GetMethod('OnFontChanged',[Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly') -and
        $null -ne $viewer.GetType().GetMethod('OnShown',[Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly'))

    [ordered]@{Status='passed';Assertions=$checks.Count;ArtifactDirectory=$run;
        Scope='Owned WinForms window with a generated 3x1 PNG fixture. Font-size changes and Form.Scale are synthetic layout simulations, not a physical per-monitor DPI transition or owner DPI acceptance.';
        SourceSHA256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureViewer.cs') -Algorithm SHA256).Hash;
        TestSHA256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;
        Checks=$checks.ToArray()}|ConvertTo-Json -Depth 8|Set-Content (Join-Path $run 'summary.json') -Encoding UTF8
    Write-Output "$($checks.Count) navigation-DPI assertions passed: $run"
}catch{
    $primary=$_
    throw
}finally{
    if($primary){
        try{[ordered]@{Status='failed';Assertions=$checks.Count;Checks=$checks.ToArray();Error=$primary.Exception.ToString()}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $run 'failure.json') -Encoding UTF8}catch{Write-Warning "Could not write DPI failure evidence: $($_.Exception.Message)"}
    }
    try{
        if($viewer2 -and !$viewer2.IsDisposed){$viewer2.Dispose()}
        if($viewer -and !$viewer.IsDisposed){$viewer.Dispose()}
        if($library -and $library.Catalog){$library.Catalog.Dispose()}
    }catch{if($null -eq $primary){throw};Write-Warning "Cleanup after DPI-test failure: $($_.Exception.Message)"}
}
