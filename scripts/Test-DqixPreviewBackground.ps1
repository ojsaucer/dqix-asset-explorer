[CmdletBinding()]
param([string]$Workspace)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
. "$PSScriptRoot\DqixTestOutput.ps1"
$checks=[Collections.Generic.List[object]]::new()
$viewer=$null
$standalone=$null
$run=New-DqixTestRun 'pb'
try{
foreach($name in @('compiler-work','fixture','exports')){[void][IO.Directory]::CreateDirectory("$run\$name")}
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
$preparedWorkspace=$Workspace
if([string]::IsNullOrWhiteSpace($preparedWorkspace)){$preparedWorkspace=$env:DQIX_PREPARED_WORKSPACE}
if([string]::IsNullOrWhiteSpace($preparedWorkspace) -or !(Test-Path -LiteralPath (Join-Path $preparedWorkspace 'UNPACKED\data\data\pack_lv5\fi_s7.bin') -PathType Leaf)){
    Write-Output ('SKIP Preview background font export: pass -Workspace or set DQIX_PREPARED_WORKSPACE to a prepared workspace containing UNPACKED\data\data\pack_lv5\fi_s7.bin. The four font-mask export cases did not run.')
    return
}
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
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$helpers += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
if (!('DqixPixelCanvas' -as [type])) { & "$PSScriptRoot\CompileAll2.ps1" 6>$null }
$standalone=[DqixPixelCanvas]::new()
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
    $checkpointPath=Join-Path $preparedWorkspace 'checkpoint\viewer-checkpoint.json'
    if(!(Test-Path -LiteralPath $checkpointPath -PathType Leaf)){throw "Prepared workspace checkpoint is missing: $checkpointPath"}
    $checkpoint=Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8|ConvertFrom-Json
    $fontPackage=@($checkpoint.ResourcePackages.Packages|Where-Object Kind -eq 'fonts')
    if($fontPackage.Count -ne 1){throw 'Prepared workspace checkpoint must contain exactly one verified font resource package.'}
    $manifestPath=Join-Path $preparedWorkspace 'FONT_MASK_LIBRARY\manifest.json'
    $actualManifestHash=(Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
    Assert 'Prepared schema-2 font pin matches the sealed manifest' ($actualManifestHash -ceq [string]$fontPackage[0].ManifestSHA256)
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),"$run\fixture",[string[]]@())
    $viewer=[DqixTextureViewer]::new($library,"$run\selections");$viewer.SuppressErrorDialogs=$true;$viewer.FontWorkspace=$preparedWorkspace;$viewer.FontManifestSHA256=[string]$fontPackage[0].ManifestSHA256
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
    # The font export reads the prepared bank and verified font package at runtime from this workspace.
    $fonts.SelectEntry('f8:0:8140');$fontId='f8:0:8140';$fontHash=$fonts.Library.ById[$fontId].SHA256
    foreach($name in @('White','Black','Gray','Checkerboard')){
        $dropdown.SelectedItem=$name
        $fonts.SetSelected($fontId,$true);$out=$fonts.ExportSelected("$run\exports")
        Assert "$name font native mask export retains exact alpha and bytes" ((Get-FileHash "$out\f8-000.png").Hash -eq $fontHash)
    }
    Assert 'Default can be restored without changing native source, thumbnail bytes or pixel hash' ($dropdown.SelectedItem -eq 'Checkerboard' -and (Get-FileHash "$run\fixture\native.png").Hash -eq $pngHash -and (Get-FileHash "$run\fixture\thumbnail.png").Hash -eq $thumbHash -and [DqixTextureCatalog]::Read("$run\fixture\native.png").Hash -eq $pixel.Hash)
    foreach($gridName in @('Textures','SpriteResults')){
        $style=$viewer.Controls.Find($gridName,$true)[0].Columns['Thumbnail'].DefaultCellStyle
        Assert "$gridName Checkerboard choice restores original inherited thumbnail background" ($style.BackColor.IsEmpty -and $style.SelectionBackColor.IsEmpty)
    }
    Assert 'No visible viewer window or model renderer was opened' (!$viewer.Visible -and $null -eq $viewer.ModelBrowser)
    # Zoom in/out, fit, checkerboard toggle and read-only palette inspection.
    function ClickControl($Control){$Control.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($Control,@([EventArgs]::Empty))}
    $nativeTools=@($native.Parent.Controls|Where-Object {$_.Controls.Find('TextureZoomIn',$false).Count -eq 1})[0]
    $zoomIn=$nativeTools.Controls.Find('TextureZoomIn',$false)[0]
    $zoomOut=$nativeTools.Controls.Find('TextureZoomOut',$false)[0]
    $zoomFit=$nativeTools.Controls.Find('TextureFit',$false)[0]
    $zoomOne=$nativeTools.Controls.Find('TextureOneToOne',$false)[0]
    $zoomBox=$nativeTools.Controls.Find('TextureZoom',$false)[0]
    $native.SetImage((MakeImage));$native.Size=[Drawing.Size]::new(64,48);$native.Zoom=1
    ClickControl $zoomIn;ClickControl $zoomIn
    Assert 'Zoom in doubles the display zoom and keeps the zoom box in step' ($native.Zoom -eq 4 -and [int]$zoomBox.SelectedItem -eq 4)
    ClickControl $zoomIn;ClickControl $zoomIn;ClickControl $zoomIn
    Assert 'Zoom in stops at the 8x whole-pixel limit' ($native.Zoom -eq 8)
    ClickControl $zoomOut;ClickControl $zoomOut;ClickControl $zoomOut;ClickControl $zoomOut
    Assert 'Zoom out halves the display zoom and stops at 1:1' ($native.Zoom -eq 1 -and [int]$zoomBox.SelectedItem -eq 1)
    ClickControl $zoomOne;$native.Zoom=4;ClickControl $zoomOne
    Assert '1:1 returns the preview to true size pixels' ($native.Zoom -eq 1 -and [int]$zoomBox.SelectedItem -eq 1)
    ClickControl $zoomFit
    Assert 'Fit chooses the largest whole zoom that fits the preview pane' ($native.Zoom -eq $native.FitZoom() -and $native.Zoom -eq 8)
    $checker=$viewer.Controls.Find('TransparencyCheckerboard',$true)[0]
    Assert 'Transparency checkerboard toggle exists and is on by default' ($null -ne $checker -and $checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Checkerboard)
    $checker.Checked=$false
    Assert 'Turning the checkerboard toggle off shows a neutral solid preview background' (!$checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Gray -and $dropdown.SelectedItem -eq 'Gray')
    $checker.Checked=$true
    Assert 'Turning the checkerboard toggle on restores the transparency checkerboard' ($checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Checkerboard -and $dropdown.SelectedItem -eq 'Checkerboard')
    $dropdown.SelectedItem='White'
    Assert 'A solid background choice unchecks the checkerboard toggle' (!$checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::White)
    $checker.Checked=$true
    Assert 'Checking the toggle overrides a solid choice with the checkerboard' ($viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Checkerboard -and $dropdown.SelectedItem -eq 'Checkerboard')
    $report=$viewer.TextureControlReport()
    Assert 'Texture control report lists zoom, checkerboard and read-only palette controls' (@([DqixTextureViewer]::MissingTextureControls($report)).Count -eq 0 -and $report.IndexOf('CheckerboardToggle=True') -ge 0)
    # Synthetic PALT/BNCL palette + 4bpp CHAR tile sheet, bank 3.
    $palt=New-Object byte[] 524
    [Text.Encoding]::ASCII.GetBytes('PALT').CopyTo($palt,0)
    $palt[8]=0;$palt[9]=2;$palt[10]=0;$palt[11]=0
    function PutColor555($Bytes,[int]$Index,[int]$Value){$at=12+$Index*2;$Bytes[$at]=$Value -band 0xFF;$Bytes[$at+1]=($Value -shr 8) -band 0xFF}
    PutColor555 $palt 48 0x001F;PutColor555 $palt 49 0x03E0;PutColor555 $palt 50 0x7C00;PutColor555 $palt 63 0x7FFF
    [IO.File]::WriteAllBytes("$run\fixture\palette.bncl",$palt)
    $tiles=New-Object byte[] 48
    [Text.Encoding]::ASCII.GetBytes('CHAR').CopyTo($tiles,0)
    $tiles[4]=1;$tiles[6]=1;$tiles[8]=1;$tiles[10]=0;$tiles[11]=0x7C;$tiles[12]=32
    $tiles[16]=0x10;$tiles[17]=0x22
    [IO.File]::WriteAllBytes("$run\fixture\tiles.bncg",$tiles)
    $pal=[DqixTexturePaletteReader]::Read("$run\fixture\palette.bncl",'per-tile:screen-evidenced','fixture.bncl','native-tile-sheet','native 8x8; bits=4; linear=False','{"TileBanks":[3]}',"$run\fixture\tiles.bncg",'')
    Assert 'PALT palette reader selects the referenced bank and expands RGB555 exactly' ($pal.Available -and $pal.Entries.Count -eq 16 -and $pal.Entries[0].Index -eq 48 -and $pal.Entries[0].Rgb555 -eq 0x001F -and $pal.Entries[0].R -eq 255 -and $pal.Entries[0].G -eq 0 -and $pal.Entries[0].B -eq 0 -and $pal.Entries[0].Hex -eq 'FF0000' -and $pal.Entries[1].Hex -eq '00FF00' -and $pal.Entries[2].Hex -eq '0000FF' -and $pal.Entries[15].Hex -eq 'FFFFFF')
    Assert 'Palette entry usage follows the tile pixels and bank' ($pal.UsedCount -eq 3 -and $pal.Entries[0].Used -and $pal.Entries[1].Used -and $pal.Entries[2].Used -and !$pal.Entries[3].Used -and $pal.Entries[15].Used -eq $false)
    Assert 'Palette summary names entries, used count and source encoding' ($pal.Describe() -match '16 entries, 3 used' -and $pal.Describe() -match 'Palette banks used: 3' -and $pal.Describe() -match 'RGB555')
    # Synthetic 4bpp SPR with an embedded palette.
    $spr=New-Object byte[] 88
    $spr[0]=1;$spr[2]=3;$spr[4]=8;$spr[6]=8;$spr[8]=1
    $spr[20]=0x10;$spr[21]=0x10
    $spr[52]=16
    $spr[56]=0x1F;$spr[58]=0xE0;$spr[59]=0x03
    [IO.File]::WriteAllBytes("$run\fixture\palette.spr",$spr)
    $spritePal=[DqixTexturePaletteReader]::Read("$run\fixture\palette.spr",'embedded','fixture.spr','sprite-part','row-major; frame=0; part=0; bits=4','','', '')
    Assert 'SPR embedded palette is read with its 4bpp entry range and used indices' ($spritePal.Available -and $spritePal.Entries.Count -eq 16 -and $spritePal.Bits -eq 4 -and $spritePal.UsedCount -eq 2 -and $spritePal.Entries[0].Hex -eq 'FF0000' -and $spritePal.Entries[1].Hex -eq '00FF00' -and $spritePal.Note -match 'transparent key')
    $missing=[DqixTexturePaletteReader]::Read("$run\fixture\none.nsbmd",'p','source','nitro-texture','','','','')
    Assert 'A missing palette source gives a named read-only reason' (!$missing.Available -and $missing.Entries.Count -eq 0 -and $missing.Note -match 'missing' -and $missing.Describe() -match 'Palette unavailable')
    [ordered]@{Status='passed';Assertions=$checks.Count;VisibleOwnedUiRuns=0;Scope='Unshown fixture controls; actual canvas and thumbnail paint handlers; exact native/font exports';Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    "$($checks.Count) preview background assertions passed: $run"
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    throw
}finally{
    try{if($null -ne $standalone){$standalone.Dispose()}}
    finally{try{if($null -ne $viewer){$viewer.Dispose()}}finally{Clear-DqixTestRun -Path $run}}
}
