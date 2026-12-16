[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
$run=Join-Path $PSScriptRoot ('TEST_PREVIEW_BACKGROUND\run-'+[guid]::NewGuid().ToString('N'))
foreach($name in @('compiler-work','fixture','exports')){[void][IO.Directory]::CreateDirectory("$run\$name")}
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
function Field($Object,[string]$Name){return $Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,NonPublic').GetValue($Object)}
function PaintCanvas($Canvas){
    $parent=$Canvas.Parent;$dock=$Canvas.Dock;$size=$Canvas.Size
    $index=-1;$cell=$null
    if($null -ne $parent){
        $index=$parent.Controls.GetChildIndex($Canvas)
        if($parent -is [Windows.Forms.TableLayoutPanel]){$cell=$parent.GetPositionFromControl($Canvas)}
        $parent.Controls.Remove($Canvas)
    }
    $Canvas.Dock='None';$Canvas.Size=[Drawing.Size]::new(64,48)
    $bitmap=[Drawing.Bitmap]::new(64,48)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try{
        $graphics.Clear($Canvas.BackColor)
        $args=[Windows.Forms.PaintEventArgs]::new($graphics,[Drawing.Rectangle]::new(0,0,64,48))
        $Canvas.GetType().GetMethod('OnPaint',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($Canvas,[object[]]@($args))|Out-Null
    }finally{
        $graphics.Dispose();$Canvas.Dock=$dock;$Canvas.Size=$size
        if($null -ne $parent){
            if($null -ne $cell){$parent.Controls.Add($Canvas,$cell.Column,$cell.Row)}else{$parent.Controls.Add($Canvas)}
            $parent.Controls.SetChildIndex($Canvas,$index)
        }
    }
    return $bitmap
}
function MakeImage {
    $image=[Drawing.Bitmap]::new(3,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $image.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,0))
    $image.SetPixel(1,0,[Drawing.Color]::FromArgb(128,200,40,80))
    $image.SetPixel(2,0,[Drawing.Color]::FromArgb(255,17,99,231))
    return $image
}
function MakeThumbnail {
    $image=[Drawing.Bitmap]::new(60,20,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    for($y=0;$y -lt 20;$y++){for($x=0;$x -lt 60;$x++){
        $color=if($x -lt 20){[Drawing.Color]::FromArgb(0,0,0,0)}elseif($x -lt 40){[Drawing.Color]::FromArgb(128,200,40,80)}else{[Drawing.Color]::FromArgb(255,17,99,231)}
        $image.SetPixel($x,$y,$color)
    }}
    return $image
}
function AssertPaint($Canvas,[int]$Gray,[string]$Label) {
    $paint=PaintCanvas $Canvas
    try{
        $p=$paint.GetPixel(8,8)
        if($p.R -ne $Gray){Write-Warning "$Label paint diagnostic: pixel=$p size=$($Canvas.Size) client=$($Canvas.ClientRectangle) scroll=$($Canvas.AutoScrollPosition) mode=$($Canvas.Appearance.Background)"}
        Assert "$Label fully transparent pixel shows exact backdrop" ($p.A -eq 255 -and $p.R -eq $Gray -and $p.G -eq $Gray -and $p.B -eq $Gray)
        $p=$paint.GetPixel(12,8)
        $r=[int][Math]::Round((200*128+$Gray*127)/255.0);$g=[int][Math]::Round((40*128+$Gray*127)/255.0);$b=[int][Math]::Round((80*128+$Gray*127)/255.0)
        Assert "$Label semitransparent pixel composites without becoming a palette change" ($p.A -eq 255 -and [Math]::Abs($p.R-$r) -le 1 -and [Math]::Abs($p.G-$g) -le 1 -and [Math]::Abs($p.B-$b) -le 1)
        $p=$paint.GetPixel(16,8);Assert "$Label opaque pixel is unchanged" ($p.ToArgb() -eq [Drawing.Color]::FromArgb(255,17,99,231).ToArgb())
    }finally{$paint.Dispose()}
}
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$helpers += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
Add-Type -Path @($helpers|ForEach-Object {Join-Path $PSScriptRoot $_}) -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',(Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),(Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$viewer=$null;$standalone=[DqixPixelCanvas]::new()
try{
    $image=MakeImage
    try{$image.Save("$run\fixture\native.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
    $thumbnailImage=MakeThumbnail
    try{$thumbnailImage.Save("$run\fixture\thumbnail.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$thumbnailImage.Dispose()}
    [IO.File]::WriteAllBytes("$run\fixture\source.bin",[byte[]]@(1,2,3))
    $pngHash=(Get-FileHash "$run\fixture\native.png").Hash
    $thumbHash=(Get-FileHash "$run\fixture\thumbnail.png").Hash
    $sourceHash=(Get-FileHash "$run\fixture\source.bin").Hash
    $pixel=[DqixTextureCatalog]::Read("$run\fixture\native.png")
    $asset=[pscustomobject]@{AssetId='background-fixture';Path='native.png';ThumbnailPath='thumbnail.png';SourceTexture='transparent-fixture';Width='3';Height='1';Category='UI';PixelHash=$pixel.Hash;OccurrenceCount='1'}
    $occurrence=[pscustomobject]@{AssetId=$asset.AssetId;CanonicalPath='native.png';Source='fixture';SourcePath='source.bin';SourceSHA256=$sourceHash;Kind='tile';SourceTexture='transparent-fixture';Width='3';Height='1';PixelHash=$pixel.Hash}
    $asset|Export-Csv "$run\fixture\assets.csv" -NoTypeInformation -Encoding UTF8
    $occurrence|Export-Csv "$run\fixture\occurrences.csv" -NoTypeInformation -Encoding UTF8
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),"$run\fixture",[string[]]@())
    $viewer=[DqixTextureViewer]::new($library,"$run\selections");$viewer.SuppressErrorDialogs=$true;$viewer.FontWorkspace=$PSScriptRoot
    $viewer.AttachMaps([Management.Automation.PSObject[]]@())
    $viewer.GetType().GetMethod('RefreshMatches',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,@())|Out-Null
    $dropdown=$viewer.Controls.Find('PreviewBackground',$true)[0]
    Assert 'Beginner-friendly global dropdown preserves checkerboard default and offers exact choices' ($dropdown.SelectedItem -eq 'Checkerboard' -and ($dropdown.Items -join ',') -eq 'Checkerboard,White,Black,Gray' -and $dropdown.AccessibleDescription.Contains('Display only'))
    Assert 'Existing canvas standalone default remains checkerboard' ($standalone.Appearance.Background -eq 'Checkerboard')
    $native=Field $viewer 'nativeCanvas';$sprite=Field $viewer 'spriteCanvas';$map=$viewer.MapBrowser.PreviewCanvas
    $standalone.Size=[Drawing.Size]::new(64,48);$standalone.SetImage((MakeImage));$standalone.Zoom=4;$standalone.FixedCanvasSize=[Drawing.Size]::new(8,1)
    $paint=PaintCanvas $standalone
    try{Assert 'Existing checkerboard gray tile values are unchanged' ($paint.GetPixel(8,8).R -eq 205 -and $paint.GetPixel(32,8).R -eq 158)}finally{$paint.Dispose()}
    # No window is shown: exercise section state and the actual production paint path.
    $viewer.NavigateTo('Sprites');$viewer.NavigateTo('Fonts')
    $fonts=$viewer.FontBrowser
    Assert 'Fonts remains lazy until navigation and joins the existing global preference' ([object]::ReferenceEquals($fonts.Canvas.Appearance,$viewer.PreviewAppearance))
    $native.SetImage((MakeImage));$sprite.SetImage((MakeImage));$map.SetImage((MakeImage));$fonts.Canvas.SetImage((MakeImage))
    foreach($canvas in @($native,$sprite,$map,$fonts.Canvas)){$canvas.Size=[Drawing.Size]::new(64,48);$canvas.Zoom=4}
    $events=0;$invalidate=0
    $standalone.Appearance=$viewer.PreviewAppearance;$standalone.CreateControl()
    $viewer.PreviewAppearance.add_Changed({$script:events++})
    $standalone.add_Invalidated({$script:invalidate++})
    foreach($choice in @(@('White',255),@('Black',0),@('Gray',128))){
        $dropdown.SelectedItem=$choice[0]
        Assert "$($choice[0]) global choice matches exact neutral RGB" ($viewer.PreviewAppearance.SolidColor.ToArgb() -eq [Drawing.Color]::FromArgb($choice[1],$choice[1],$choice[1]).ToArgb())
        foreach($pair in @(@('Textures',$native),@('Sprites',$sprite),@('Maps',$map),@('Fonts',$fonts.Canvas))){
            Assert "$($pair[0]) observes $($choice[0]) without replacing image or zoom" ([object]::ReferenceEquals($pair[1].Appearance,$viewer.PreviewAppearance) -and $pair[1].Zoom -eq 4 -and $pair[1].Image.GetPixel(1,0).A -eq 128)
            AssertPaint $pair[1] $choice[1] "$($pair[0])/$($choice[0])"
        }
        foreach($gridName in @('Textures','SpriteResults')){
            $grid=$viewer.Controls.Find($gridName,$true)[0]
            $grid.Rows.Clear()
            $row=$grid.Rows[$grid.Rows.Add($false,(MakeThumbnail),'fixture','3 x 1','UI','1')]
            $imageCell=$row.Cells['Thumbnail'];$gridParent=$grid.Parent;$gridDock=$grid.Dock
            $gridParent.Controls.Remove($grid);$grid.Dock='None';$grid.Size=[Drawing.Size]::new(64,48);$grid.Visible=$true
            $grid.ColumnHeadersVisible=$false
            foreach($column in $grid.Columns){$column.Visible=$column.Name -eq 'Thumbnail'}
            $row.Height=42;$grid.ClearSelection()
            $thumbnail=[Drawing.Bitmap]::new(64,48)
            try{
                $grid.DrawToBitmap($thumbnail,[Drawing.Rectangle]::new(0,0,64,48))
                $bounds=[Drawing.Rectangle]::Inflate($grid.GetCellDisplayRectangle(1,0,$false),-2,-2)
                $width=$bounds.Width;$height=[int][Math]::Round($width/3.0);$y=$bounds.Y+[int](($bounds.Height-$height)/2)+[int]($height/2)
                $x=$bounds.X+[int]($width/6)
                $p=$thumbnail.GetPixel($x,$y)
                if($p.R -ne $choice[1]){Write-Warning "$gridName thumbnail diagnostic: point=$x,$y pixel=$p bounds=$bounds style=$($imageCell.InheritedStyle.BackColor) selected=$($row.Selected)"}
                Assert "$gridName transparent thumbnail shows $($choice[0]) through production paint handler" ($p.R -eq $choice[1] -and $p.G -eq $choice[1] -and $p.B -eq $choice[1])
                $x=$bounds.X+[int]($width/2)
                $p=$thumbnail.GetPixel($x,$y)
                $r=[int][Math]::Round((200*128+$choice[1]*127)/255.0);$g=[int][Math]::Round((40*128+$choice[1]*127)/255.0);$b=[int][Math]::Round((80*128+$choice[1]*127)/255.0)
                Assert "$gridName semitransparent thumbnail composites on $($choice[0])" ($p.A -eq 255 -and [Math]::Abs($p.R-$r) -le 1 -and [Math]::Abs($p.G-$g) -le 1 -and [Math]::Abs($p.B-$b) -le 1)
                $x=$bounds.X+[int]($width*5/6)
                $p=$thumbnail.GetPixel($x,$y);Assert "$gridName opaque thumbnail is unchanged" ($p.ToArgb() -eq [Drawing.Color]::FromArgb(255,17,99,231).ToArgb())
            }finally{
                $thumbnail.Dispose();$imageCell.Value.Dispose();$grid.Rows.Clear()
                foreach($column in $grid.Columns){$column.Visible=$true}
                $grid.ColumnHeadersVisible=$true;$grid.Dock=$gridDock;$gridParent.Controls.Add($grid)
            }
        }
        $export=$library.Export([string[]]@($asset.AssetId),"$run\exports",$null,$null)
        $exportPng=@(Get-ChildItem "$($export.OutputDirectory)\textures" -File *.png)
        Assert "$($choice[0]) original PNG export bytes are unchanged" ($exportPng.Count -eq 1 -and (Get-FileHash $exportPng[0].FullName).Hash -eq $pngHash)
    }
    if($events -ne 3 -or $invalidate -lt 3){Write-Warning "Repaint counters: change=$events invalidation=$invalidate handle=$($standalone.IsHandleCreated)"}
    Assert 'Appearance change notifies and invalidates a live canvas for immediate repaint' ($events -eq 3 -and $invalidate -ge 3)
    $viewer.PreviewAppearance.Background=[DqixPreviewBackground]::Gray
    Assert 'Selecting the same backdrop does not trigger duplicate repaint' ($events -eq 3)
    $dropdown.SelectedItem='Checkerboard'
    $grayRestored=PaintCanvas $standalone
    try{Assert 'Restoring Checkerboard actually restores the existing light/dark pattern' ($grayRestored.GetPixel(8,8).R -eq 205 -and $grayRestored.GetPixel(32,8).R -eq 158)}finally{$grayRestored.Dispose()}
    $dropdown.SelectedItem='Gray'
    $fonts.Canvas.Zoom=8;$viewer.NavigateTo('Maps');$viewer.NavigateTo('Fonts')
    Assert 'Global background and Fonts zoom survive section switches' ($dropdown.SelectedItem -eq 'Gray' -and $fonts.Canvas.Appearance.Background -eq 'Gray' -and $fonts.Canvas.Zoom -eq 8)
    foreach($section in @('Sprites','Textures','Maps','Fonts')){
        $viewer.NavigateTo($section)
        Assert "$section navigation retains the global background choice" ($dropdown.SelectedItem -eq 'Gray' -and $viewer.PreviewAppearance.Background -eq 'Gray')
    }
    # A font mask reads the ROM banks under UNPACKED. A clean checkout has none, so this case is named
    # as skipped instead of failing on a file that never ships.
    if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'UNPACKED\data\data\pack_lv5\fi_s7.bin'))) {
        Write-Output ('SKIP Preview background font export: font mask bank in ' + (Join-Path $PSScriptRoot 'UNPACKED\data\data\pack_lv5') + ' is not in this checkout. The four font-mask export cases did not run.')
        # The block below leaves Checkerboard selected; the next case expects that state.
        $dropdown.SelectedItem='Checkerboard'
    } else {
    $fonts.SelectEntry('f8:0:8140');$fontId='f8:0:8140';$fontHash=$fonts.Library.ById[$fontId].SHA256
    foreach($name in @('White','Black','Gray','Checkerboard')){
        $dropdown.SelectedItem=$name
        $fonts.SetSelected($fontId,$true);$out=$fonts.ExportSelected("$run\exports")
        Assert "$name font native mask export retains exact alpha and bytes" ((Get-FileHash "$out\f8-000.png").Hash -eq $fontHash)
    }
    }
    Assert 'Default can be restored without changing native source, thumbnail bytes or pixel hash' ($dropdown.SelectedItem -eq 'Checkerboard' -and (Get-FileHash "$run\fixture\native.png").Hash -eq $pngHash -and (Get-FileHash "$run\fixture\thumbnail.png").Hash -eq $thumbHash -and [DqixTextureCatalog]::Read("$run\fixture\native.png").Hash -eq $pixel.Hash)
    foreach($gridName in @('Textures','SpriteResults')){
        $style=$viewer.Controls.Find($gridName,$true)[0].Columns['Thumbnail'].DefaultCellStyle
        Assert "$gridName Checkerboard choice restores original inherited thumbnail background" ($style.BackColor.IsEmpty -and $style.SelectionBackColor.IsEmpty)
    }
    Assert 'No visible viewer window or model renderer was opened' (!$viewer.Visible -and $null -eq $viewer.ModelBrowser)
    [ordered]@{Status='passed';Assertions=$checks.Count;VisibleOwnedUiRuns=0;Scope='Unshown fixture controls; actual canvas and thumbnail paint handlers; exact native/font exports';Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    "$($checks.Count) preview background assertions passed: $run"
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    throw
}finally{$standalone.Dispose();if($null -ne $viewer){$viewer.Dispose()}}
