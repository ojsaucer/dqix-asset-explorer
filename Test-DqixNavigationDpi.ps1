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
$paths=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs',
    'DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs',
    'DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs',
    'DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs',
    'DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$paths += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$paths += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$refs=@('System.Drawing','System.Windows.Forms','System.Core',
    'System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),
    [Management.Automation.PSObject].Assembly.Location)
$cacheDirectory=$env:DQIX_COMPILE_CACHE
if(![String]::IsNullOrWhiteSpace($cacheDirectory)){
    $fingerprint=(@($paths|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}) -join ':')
    $sha=[Security.Cryptography.SHA256]::Create()
    $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint+"`n"+($refs -join "`n"))))).Replace('-','').ToLowerInvariant()
    $sha.Dispose()
    [void][IO.Directory]::CreateDirectory($cacheDirectory)
    $dll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.dll')
    if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
        $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompilePaths_'+$key.Substring(0,24)))
        $owned=$false
        try{
            try{$owned=$mutex.WaitOne(180000)}catch [Threading.AbandonedMutexException]{$owned=$true}
            if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
                $tempDll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.'+$PID+'.'+[guid]::NewGuid().ToString('N')+'.tmp.dll')
                try{
                    Add-Type -Path $paths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -ErrorAction Stop
                    [IO.File]::Move($tempDll,$dll)
                }finally{
                    if(Test-Path -LiteralPath $tempDll){Remove-Item -LiteralPath $tempDll -Force -ErrorAction SilentlyContinue}
                }
            }
        }finally{
            if($owned){try{$mutex.ReleaseMutex()}catch{}}
            $mutex.Dispose()
        }
    }
    foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
}else{
    Add-Type -Path $paths -ReferencedAssemblies $refs
}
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
function Assert-SectionsFit([string]$Label,[Windows.Forms.Form]$Viewer){
    $shell=Field $Viewer 'navigationLayout';$navigation=Field $Viewer 'navigation';$hint=Field $Viewer 'navigationHint'
    $navWidth=[int]$shell.ColumnStyles[0].Width
    $failures=[Collections.Generic.List[string]]::new()
    foreach($name in @('SectionAllFiles','SectionTextures','SectionSprites','SectionMaps','SectionModels','SectionFonts','SectionSymbols')){
        $button=$Viewer.Controls.Find($name,$true)[0]
        $measure=Measure-Section $button
        if(!$button.Visible -or !$button.Enabled){$failures.Add("$name not reachable")}
        if($button.Width -gt $navWidth-6){$failures.Add("$name width $($button.Width) overflows nav $navWidth")}
        if($measure.MaxWidth -gt $button.ClientSize.Width-4){$failures.Add("$name text $($measure.MaxWidth) > client $($button.ClientSize.Width)")}
        if($measure.Height -gt $button.ClientSize.Height-2){$failures.Add("$name text height $($measure.Height) > client $($button.ClientSize.Height)")}
    }
    if($hint.Width -gt $navWidth-18){$failures.Add("hint $($hint.Width) > $($navWidth-18)")}
    if($navigation.HorizontalScroll.Visible){$first=$Viewer.Controls.Find('SectionAllFiles',$true)[0];$failures.Add("unexpected horizontal scroll [client=$($navigation.ClientSize.Width) display=$($navigation.DisplayRectangle.Width) navSize=$($navigation.Width)x$($navigation.Height) firstLeft=$($first.Left) firstWidth=$($first.Width) firstRight=$($first.Right) hintRight=$($hint.Right) vscroll=$($navigation.VerticalScroll.Visible) padding=$($navigation.Padding) margin=$($first.Margin)]")}
    if(!$navigation.AutoScroll){$failures.Add('navigation is not scroll-capable')}
    Assert ("$Label keeps every section label fully measured and reachable [nav=$navWidth; "+($failures -join '; ')+']') ($failures.Count -eq 0)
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
    $shell=Field $viewer 'navigationLayout';$navigation=Field $viewer 'navigation'
    Assert 'Default 100% layout keeps the established 150 px section column' ([int]$shell.ColumnStyles[0].Width -eq 150)
    Assert 'Default 100% layout keeps the 132 x 56 section buttons' ((Control 'SectionTextures').Width -eq 132 -and (Control 'SectionTextures').Height -eq 56)
    $accessible=$true
    foreach($name in @('Textures','Sprites','Maps','Models','Fonts','Symbols')){
        $button=Control ('Section'+$name)
        $expected=if($name -eq 'Symbols'){'Battle UI'}else{$name}
        if($button.AccessibleName -ne $expected -or $button.TabIndex -lt 0){$accessible=$false}
    }
    Assert 'Every default section button has its own accessible label and tab position' $accessible
    Assert-SectionsFit 'Default 100% layout' $viewer

    $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents()
    Assert-SectionsFit 'Minimum 980 x 650 window' $viewer
    $last=Control 'SectionSymbols';$navigation.ScrollControlIntoView($last);[Windows.Forms.Application]::DoEvents()
    Assert 'At the minimum window a later section remains reachable by scrolling' ($last.Visible -and ($navigation.VerticalScroll.Visible -or $last.Top+$last.Height -le $navigation.ClientSize.Height+1))

    $viewer.Size=[Drawing.Size]::new(1350,850);[Windows.Forms.Application]::DoEvents()
    $baseWidth=[int]$shell.ColumnStyles[0].Width
    $baseFont=$viewer.Font
    $viewer.Font=[Drawing.Font]::new($baseFont.FontFamily,[single]($baseFont.Size*1.5),$baseFont.Style)
    [Windows.Forms.Application]::DoEvents()
    $scaledWidth=[int]$shell.ColumnStyles[0].Width
    Assert ("A changed 1.5x font grows the section column from runtime measurements [base=$baseWidth scaled=$scaledWidth font=$($viewer.Font.Size)]") ($scaledWidth -gt $baseWidth -and (Control 'SectionTextures').Height -ge 56)
    Assert-SectionsFit 'Changed 1.5x font' $viewer
    $viewer.NavigateTo('Sprites');$viewer.NavigateTo('Textures');[Windows.Forms.Application]::DoEvents()
    Assert 'Section navigation still switches and restores layout after font growth' ($viewer.ActiveSection -eq 'Textures')
    Assert-SectionsFit 'Section switch after font growth' $viewer

    $dark=Control 'DarkMode';$wasDark=$dark.Checked;$dark.Checked=!$wasDark;[Windows.Forms.Application]::DoEvents()
    Assert-SectionsFit 'Dark theme at the changed font' $viewer
    $dark.Checked=$wasDark;[Windows.Forms.Application]::DoEvents()
    Assert-SectionsFit 'Light theme restored at the changed font' $viewer

    $viewer.Scale([Drawing.SizeF]::new(1.25,1.25));[Windows.Forms.Application]::DoEvents()
    Assert-SectionsFit 'Synthetic Form.Scale 1.25 layout' $viewer

    $viewer.Font=[Drawing.Font]::new($baseFont.FontFamily,[single]($baseFont.Size*2),$baseFont.Style)
    $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents()
    Assert-SectionsFit 'Synthetic 2x font at the minimum window' $viewer
    $navigation.ScrollControlIntoView((Control 'SectionSymbols'));[Windows.Forms.Application]::DoEvents()
    Assert 'The last section stays reachable at synthetic 2x font and minimum size' ((Control 'SectionSymbols').Visible)

    $viewer2=[DqixTextureViewer]::new($library,"$run\selections-initial")
    $viewer2.SuppressErrorDialogs=$true
    $viewer2.Font=[Drawing.Font]::new($viewer2.Font.FontFamily,[single]($viewer2.Font.Size*1.5),$viewer2.Font.Style)
    $viewer2.Show();[Windows.Forms.Application]::DoEvents()
    Assert-SectionsFit 'Initial display with a pre-set 1.5x font' $viewer2
    $viewer2.Dispose();[Windows.Forms.Application]::DoEvents()
    $viewer2=$null

    # The Text surface: a section that exists, and a panel that reads a table, lists its strings
    # with encoding evidence, searches them and exports CSV without a workspace of real data.
    $viewerTabs=[Windows.Forms.TabControl](Control 'InspectorTabs')
    Assert 'The heading offers a Text button and the window has a Text tab' ((Control 'OpenText') -ne $null -and $viewerTabs.TabPages['TextTab'] -ne $null)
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
        SourceSHA256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'DqixTextureViewer.cs') -Algorithm SHA256).Hash;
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
