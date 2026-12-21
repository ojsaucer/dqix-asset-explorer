# Synthetic model viewport resize and scene-thumbnail cache-boundary regression.
# No prepared ROM, native asset, existing cache or export is modified. Runs in a fresh
# Windows PowerShell 5.1 STA process and uses a new short task root.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
if('DqixModelBrowser' -as [type]){throw 'Run in a fresh PowerShell process.'}
if(!$TestRoot){$TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\mv-'+[guid]::NewGuid().ToString('N').Substring(0,6))}
$TestRoot=[IO.Path]::GetFullPath($TestRoot)
if($TestRoot.Length -gt 120){throw 'Use a short local test root (LOCALAPPDATA\Temp\opencode\mv-<6>).'}
[IO.Directory]::CreateDirectory($TestRoot)|Out-Null
$run=Join-Path $TestRoot ('run-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
$log=Join-Path $run 'viewport-resize.log'
$script:checks=0
function Assert([string]$Name,[bool]$Passed){if(!$Passed){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Pump([int]$N=5){for($i=0;$i -lt $N;$i++){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15}}
function Field($Object,[string]$Name){return $Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,Public,NonPublic').GetValue($Object)}
function SetField($Object,[string]$Name,$Value){$Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($Object,$Value)}
function InvokePrivate($Object,[string]$Name,[object[]]$Arguments){return $Object.GetType().GetMethod($Name,[Reflection.BindingFlags]'Instance,Public,NonPublic').Invoke($Object,$Arguments)}
function InvokeStatic([type]$Type,[string]$Name,[object[]]$Arguments){return $Type.GetMethod($Name,[Reflection.BindingFlags]'Static,Public,NonPublic').Invoke($null,$Arguments)}
function Near([double]$A,[double]$B,[double]$Tolerance=0.001){return [math]::Abs($A-$B) -le $Tolerance}
function Capture([Drawing.Bitmap]$Image){return ,@([DqixViewportProbe]::Bounds($Image,[Drawing.Color]::FromArgb(28,32,42).ToArgb()))}
function Fits($Box,[int]$Width,[int]$Height){
    return ($Box[4] -gt 20 -and $Box[0] -gt 0 -and $Box[1] -gt 0 -and $Box[2] -lt $Width-1 -and $Box[3] -lt $Height-1)
}
function Disposed([Drawing.Bitmap]$Image){try{[void]$Image.GetHbitmap();return $false}catch{return $true}}

& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
public static class DqixViewportProbe {
    public static string Hash(Bitmap bitmap) {
        using (SHA256 sha = SHA256.Create()) {
            Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                byte[] row = new byte[data.Stride];
                for (int y = 0; y < bitmap.Height; y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, data.Stride);
                    sha.TransformBlock(row, 0, data.Stride, null, 0);
                }
            } finally { bitmap.UnlockBits(data); }
            sha.TransformFinalBlock(new byte[0], 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "");
        }
    }
    public static int[] Bounds(Bitmap bitmap, int backgroundArgb) {
        Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int minX = bitmap.Width, minY = bitmap.Height, maxX = -1, maxY = -1, count = 0;
        try {
            byte[] row = new byte[data.Stride];
            for (int y = 0; y < bitmap.Height; y++) {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, data.Stride);
                for (int x = 0; x < bitmap.Width; x++) {
                    int argb = BitConverter.ToInt32(row, x * 4);
                    if (argb != backgroundArgb) {
                        count++; if (x < minX) minX = x; if (y < minY) minY = y;
                        if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                    }
                }
            }
        } finally { bitmap.UnlockBits(data); }
        return new int[] { minX, minY, maxX, maxY, count };
    }
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);
}
'@ -ReferencedAssemblies System.Drawing

$workspace=Join-Path $run 'ws';$cache=Join-Path $workspace 'cache'
[IO.Directory]::CreateDirectory($cache)|Out-Null
$options=[DqixModelOptions]::new();$options.Workspace=$workspace;$options.CodeDirectory=$PSScriptRoot;$options.CacheDirectory='cache'
foreach($name in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixModelRaster.cs')){
    $options.HelperHashes.Add($name,(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { Join-Path $PSScriptRoot ('src\DqixDesktop\' + $name) }))).Hash)
}
$library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$workspace,[string[]]@())
$library.ModelOptions=$options
$browser=$null;$form=$null;$surface=$null
try {
    $browser=[DqixModelBrowser]::new($library,$options)
    $browser.DsScreen=$false
    $browser.UseSharedSearch()
    $form=[Windows.Forms.Form]::new();$form.Width=920;$form.Height=560;$form.Controls.Add($browser);$form.Show();Pump

    # Synthetic 12-triangle cube: no model parser, ROM or prepared asset is involved.
    $texPath=Join-Path $run 'synthetic-texture.png'
    $tex=[Drawing.Bitmap]::new(2,2)
    try {
        $tex.SetPixel(0,0,[Drawing.Color]::FromArgb(255,0,0));$tex.SetPixel(1,0,[Drawing.Color]::FromArgb(0,255,0))
        $tex.SetPixel(0,1,[Drawing.Color]::FromArgb(0,0,255));$tex.SetPixel(1,1,[Drawing.Color]::FromArgb(255,255,0))
        $tex.Save($texPath,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $tex.Dispose() }
    $part=[DqixModelPart]::new();$part.MaterialIndex=0;$part.MaterialName='synthetic';$part.HasFlatColor=$true;$part.FlatR=240;$part.FlatG=120;$part.FlatB=40
    $part.Disposition='synthetic-texture';$part.Reason='Synthetic test texture.'
    $points=@(
        [Windows.Media.Media3D.Point3D]::new(-1,-1,-1),[Windows.Media.Media3D.Point3D]::new(1,-1,-1),
        [Windows.Media.Media3D.Point3D]::new(1,1,-1),[Windows.Media.Media3D.Point3D]::new(-1,1,-1),
        [Windows.Media.Media3D.Point3D]::new(-1,-1,1),[Windows.Media.Media3D.Point3D]::new(1,-1,1),
        [Windows.Media.Media3D.Point3D]::new(1,1,1),[Windows.Media.Media3D.Point3D]::new(-1,1,1))
    foreach($point in $points){$part.Positions.Add($point)}
    foreach($index in @(0,1,2,0,2,3,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7)){$part.Indices.Add($index)}
    foreach($uv in @(@(0,0),@(1,0),@(1,1),@(0,1),@(0,0),@(1,0),@(1,1),@(0,1))){$part.UV.Add([Windows.Point]::new($uv[0],$uv[1]))}
    $part.TexturePath=$texPath;$part.TextureSHA256=(Get-FileHash -LiteralPath $texPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $mesh=[DqixModelMesh]::new();$mesh.ModelName='synthetic-cube';$mesh.Parts.Add($part);$mesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(-1,-1,-1,2,2,2)
    $result=[DqixModelResult]::new();$result.Mesh=$mesh;$result.ContextId='synthetic:viewport';$result.CacheKey='synthetic:viewport'
    $browser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($browser,$result)
    InvokePrivate $browser 'Present' @($result)|Out-Null
    Pump
    Assert 'Synthetic model presents through the software renderer' ($browser.RendererName -eq 'software' -and $browser.SceneTriangleCount -eq 12)

    # The real PictureBox cannot be resized from this host harness; substitute an equivalent
    # viewport control and drive the production RelayoutSurface path explicitly.
    $canvas=Field $browser 'canvas'
    $original=Field $browser 'surface'
    $surface=[Windows.Forms.PictureBox]::new()
    $surface.Name='ViewportProbe';$surface.SizeMode=[Windows.Forms.PictureBoxSizeMode]::Normal
    $surface.BackColor=[Drawing.Color]::FromArgb(28,32,42);$surface.Dock=[Windows.Forms.DockStyle]::None
    $canvas.Controls.Remove($original);$original.Dispose();$canvas.Controls.Add($surface);SetField $browser 'surface' $surface
    $cameraYaw=Field $browser 'yaw';$cameraPitch=Field $browser 'pitch';$selected=$browser.SelectedAssetId
    $reports=@{}
    function ResizeViewport([string]$Label,[int]$Width,[int]$Height){
        $surface.Size=[Drawing.Size]::new($Width,$Height)
        InvokePrivate $browser 'RelayoutSurface' @()|Out-Null
        Pump
        $image=$surface.Image
        $box=Capture $image
        $reports[$Label]=[pscustomobject]@{Width=$Width;Height=$Height;ImageWidth=$image.Width;ImageHeight=$image.Height;Distance=(Field $browser 'distance');Yaw=(Field $browser 'yaw');Pitch=(Field $browser 'pitch');Box=$box}
    }
    ResizeViewport 'full' 900 500
    Assert 'Viewport image matches the selected surface size' ($reports.full.ImageWidth -eq 900 -and $reports.full.ImageHeight -eq 500 -and $surface.ClientSize.Width -eq 900 -and $surface.ClientSize.Height -eq 500)
    Assert 'Full viewport contains the whole model without edge clipping' (Fits $reports.full.Box 900 500)
    $fullDistance=$reports.full.Distance

    ResizeViewport 'narrow' 420 500
    Assert 'Narrow splitter re-fits instead of cropping the model' ($reports.narrow.Distance -gt $fullDistance + 0.05 -and (Fits $reports.narrow.Box 420 500))
    Assert 'Narrow viewport has no stale-size bitmap' ($reports.narrow.ImageWidth -eq 420 -and $reports.narrow.ImageHeight -eq 500)

    ResizeViewport 'wide' 1200 700
    Assert 'Wider viewport restores the fit distance (relative zoom preserved)' (Near $reports.wide.Distance $fullDistance)
    Assert 'Wider viewport contains the whole model without edge clipping' (Fits $reports.wide.Box 1200 700)
    Assert 'Wider viewport has no stale-size bitmap' ($reports.wide.ImageWidth -eq 1200 -and $reports.wide.ImageHeight -eq 700)

    ResizeViewport 'short' 900 260
    Assert 'Short viewport contains the whole model and renders at its actual size' ((Fits $reports.short.Box 900 260) -and $reports.short.ImageWidth -eq 900 -and $reports.short.ImageHeight -eq 260)

    ResizeViewport 'tall' 500 900
    Assert 'Tall splitter re-fits horizontally and contains the whole model' ($reports.tall.Distance -gt $fullDistance + 0.05 -and (Fits $reports.tall.Box 500 900))

    Assert 'Resize preserves yaw, pitch, selection and pose state' (
        (Near $reports.tall.Yaw $cameraYaw) -and (Near $reports.tall.Pitch $cameraPitch) -and
        ($browser.SelectedAssetId -eq $selected) -and [object]::ReferenceEquals($browser.CurrentResult,$result) -and
        $browser.SceneTriangleCount -eq 12)

    # DS-screen mode is the existing fixed 256x192 inspection model: nearest integer upscale,
    # centred letterbox, and no camera refit from host aspect changes.
    $browser.DsScreen=$true
    $dsBase=Field $browser 'distance'
    ResizeViewport 'ds' 900 260
    $dsBox=$reports.ds.Box
    $expectedLeft=((900-256)/2);$expectedTop=((260-192)/2)
    Assert 'DS mode renders at the actual surface size' ($reports.ds.ImageWidth -eq 900 -and $reports.ds.ImageHeight -eq 260)
    Assert 'DS mode keeps the fixed-screen fit distance' (Near $reports.ds.Distance $dsBase)
    Assert 'DS mode keeps the model inside its centred 256x192 screen' (
        $dsBox[0] -ge $expectedLeft -and $dsBox[1] -ge $expectedTop -and
        $dsBox[2] -le ($expectedLeft+255) -and $dsBox[3] -le ($expectedTop+191) -and $dsBox[4] -gt 20)
    ResizeViewport 'dsSmall' 320 240
    Assert 'Small DS viewport has no stale-size crop' ($reports.dsSmall.ImageWidth -eq 320 -and $reports.dsSmall.ImageHeight -eq 240 -and (Fits $reports.dsSmall.Box 320 240))
    ResizeViewport 'dsBelowNative' 180 150
    Assert 'DS-screen mode downscales below native size instead of clipping a 256x192 frame' ($reports.dsBelowNative.ImageWidth -eq 180 -and $reports.dsBelowNative.ImageHeight -eq 150)
    # Put an unmistakable marker around the synthetic 256x192 source frame and invoke
    # the actual production Upscale path at the small panel size. This verifies the
    # whole fixed screen is fitted (with letterboxing), not merely a correctly-sized
    # output bitmap containing a cropped source rectangle.
    $screen=[DqixModelFrame]::new(256,192,28,32,42)
    for($y=0;$y -lt 192;$y++) { for($x=0;$x -lt 256;$x++) { if($x -lt 4 -or $x -ge 252 -or $y -lt 4 -or $y -ge 188) { $i=($y*256+$x)*4;$screen.Pixels[$i]=0;$screen.Pixels[$i+1]=0;$screen.Pixels[$i+2]=255;$screen.Pixels[$i+3]=255 } } }
    $surface.Size=[Drawing.Size]::new(180,150)
    $tinyScreen=InvokePrivate $browser 'Upscale' ([object[]]@($screen))
    try {
        $markerColor=[Drawing.Color]::FromArgb(255,0,0)
        Assert 'Downscaled DS frame preserves its top and bottom edges inside the panel' ($tinyScreen.GetPixel(90,7).ToArgb() -eq $markerColor.ToArgb() -and $tinyScreen.GetPixel(90,141).ToArgb() -eq $markerColor.ToArgb())
        Assert 'Downscaled DS frame preserves its left and right edges inside the panel' ($tinyScreen.GetPixel(0,75).ToArgb() -eq $markerColor.ToArgb() -and $tinyScreen.GetPixel(179,75).ToArgb() -eq $markerColor.ToArgb())
    } finally { $tinyScreen.Dispose() }
    $browser.DsScreen=$false
    Pump

    # Bitmap ownership: the previous viewport bitmap is released on every re-render.
    ResizeViewport 'beforeDispose' 800 500
    $previous=$surface.Image
    ResizeViewport 'afterDispose' 640 480
    Assert 'Replaced viewport bitmap is disposed, not leaked' (($previous -ne $surface.Image) -and (Disposed $previous))

    # Repeated splitter-sized alternations must not accumulate GDI objects or stale images.
    $process=[Diagnostics.Process]::GetCurrentProcess().Handle
    $gdiBefore=[DqixViewportProbe]::GetGuiResources($process,0)
    for($i=0;$i -lt 24;$i++){
        ResizeViewport ('cycle'+$i) 900 500
        ResizeViewport ('cycleN'+$i) 420 500
    }
    $gdiAfter=[DqixViewportProbe]::GetGuiResources($process,0)
    Assert 'Repeated resize keeps the image at the final viewport size' ($surface.Image.Width -eq 420 -and $surface.Image.Height -eq 500)
    Assert 'Repeated resize does not leak GDI objects' (($gdiAfter - $gdiBefore) -le 6)
    Assert 'Repeated resize preserves the selected model' ([object]::ReferenceEquals($browser.CurrentResult,$result) -and $browser.SceneTriangleCount -eq 12)

    # Model viewer inspection: control report, textures, bounds, light angle, part selection.
    $report=$browser.ControlReport()
    Assert 'Model control report lists every required control' (@([DqixModelBrowser]::MissingControls($report)).Count -eq 0)
    Assert 'Model inspection reports mesh, material and bounds' ($browser.MeshReport().Contains('Part 0') -and $browser.MaterialReport().Contains('synthetic-texture.png') -and $browser.BoundsReport().Contains('size 2 x 2 x 2'))
    Assert 'Model state label exists and is hidden after a successful present' ($browser.Controls.Find('ModelState',$true).Length -eq 1 -and -not $browser.Controls.Find('ModelState',$true)[0].Visible)
    $browser.SelectPart(0)
    Assert 'Selecting a part highlights it and reports its material' ($browser.SelectedPartIndex -eq 0 -and $browser.SelectedPartReport().Contains('Part 0') -and $browser.SelectedPartReport().Contains('synthetic-texture.png'))
    $texturedHash=[DqixViewportProbe]::Hash($surface.Image)
    $browser.Textures=$false; Pump
    $flatHash=[DqixViewportProbe]::Hash($surface.Image)
    $browser.Textures=$true; Pump
    Assert 'Texture toggle changes the rendered frame and restores it' ($texturedHash -ne $flatHash -and [DqixViewportProbe]::Hash($surface.Image) -eq $texturedHash)
    $browser.ShowBounds=$true; Pump
    $boundsHash=[DqixViewportProbe]::Hash($surface.Image)
    $raster=Field $browser 'raster'
    Assert 'Bounds toggle draws the twelve bounding-box edges' ($raster.BoundsLines.Count -eq 12 -and $boundsHash -ne $texturedHash)
    $browser.ShowBounds=$false; Pump
    $browser.Lighting=$true; $browser.LightAngle=0; Pump
    $light0=[DqixViewportProbe]::Hash($surface.Image)
    $browser.LightAngle=90; Pump
    Assert 'Light angle changes the light direction and the lit frame' ($browser.LightAngle -eq 90 -and [DqixViewportProbe]::Hash($surface.Image) -ne $light0)
    $browser.Lighting=$false; $browser.LightAngle=0; Pump
    $second=[DqixModelPart]::new();$second.MaterialIndex=1;$second.MaterialName='second';$second.HasFlatColor=$true;$second.FlatR=40;$second.FlatG=200;$second.FlatB=240
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(0.5,-0.5,0.5),[Windows.Media.Media3D.Point3D]::new(1.5,-0.5,0.5),[Windows.Media.Media3D.Point3D]::new(1,0.5,0.5))){$second.Positions.Add($p)}
    foreach($i in @(0,1,2)){$second.Indices.Add($i)}
    $mesh.Parts.Add($second)
    InvokePrivate $browser 'Present' @($result)|Out-Null
    Pump
    $partList=Field $browser 'partList'
    $rasterField=Field $browser 'raster'
    Assert 'Mesh selection defaults to No selection and keeps Wireframe off' ($partList.Items.Count -eq 3 -and $partList.Items[0] -eq 'No selection' -and $partList.SelectedIndex -eq 0 -and $browser.SelectedPartIndex -eq -1 -and $rasterField.HighlightPart -eq -1 -and -not $browser.Wireframe)
    $noPart=[DqixViewportProbe]::Hash($surface.Image)
    $browser.SelectPart(0); Pump
    Assert 'Selecting the first part adds its outline and report' ($partList.SelectedIndex -eq 1 -and $browser.SelectedPartIndex -eq 0 -and $browser.SelectedPartReport().Contains('Part 0') -and [DqixViewportProbe]::Hash($surface.Image) -ne $noPart)
    $browser.SelectPart(-1); Pump
    Assert 'Choosing No selection returns the frame without a part outline' ($partList.SelectedIndex -eq 0 -and $browser.SelectedPartIndex -eq -1 -and $rasterField.HighlightPart -eq -1 -and [DqixViewportProbe]::Hash($surface.Image) -eq $noPart)
    $browser.SelectPart(1); Pump
    Assert 'Selecting the second part changes the highlight and report' ($browser.SelectedPartIndex -eq 1 -and $browser.SelectedPartReport().Contains('second') -and [DqixViewportProbe]::Hash($surface.Image) -ne $noPart)
    InvokePrivate $browser 'Present' @($result)|Out-Null; Pump
    Assert 'Switching model resets part selection to No selection' ($browser.SelectedPartIndex -eq -1 -and $rasterField.HighlightPart -eq -1 -and $partList.SelectedIndex -eq 0 -and $partList.Items[0] -eq 'No selection')
    $wireOff=[DqixViewportProbe]::Hash($surface.Image)
    $browser.Wireframe=$true; Pump
    Assert 'Wireframe lines appear only when the Wireframe option is on' ($browser.Wireframe -and [DqixViewportProbe]::Hash($surface.Image) -ne $wireOff)
    $browser.Wireframe=$false; Pump

    # Model filter groups use catalog/source categories, and the animations panel is opt-in.
    $combo=$browser.Controls.Find('ModelGroupFilter',$true)[0]
    Assert 'Filter by control lists every model group with All first' ($combo.Items.Count -eq [DqixModelCatalogGroups]::Names.Length -and [string]$combo.Items[0] -eq 'All' -and [string]$combo.Items[1] -eq 'Effects' -and [string]$combo.Items[2] -eq 'Characters')
    $animBox=$browser.Controls.Find('ModelAnimationsPanel',$true)[0]
    Assert 'Animations panel is hidden by default via an unchecked checkbox' ((-not $animBox.Checked) -and (-not $browser.ShowAnimationsPanel))
    $script:animChanges=0
    $animHandler=[Action]{ $script:animChanges++ }
    $browser.add_AnimationsPanelChanged($animHandler)
    $animBox.Checked=$true; Pump
    Assert 'Animations checkbox shows the panel and raises its change event' ($browser.ShowAnimationsPanel -and $script:animChanges -eq 1)
    $animBox.Checked=$false; Pump
    Assert 'Animations checkbox hides the panel again' ((-not $browser.ShowAnimationsPanel) -and $script:animChanges -eq 2)
    $browser.remove_AnimationsPanelChanged($animHandler)
    InvokePrivate $browser 'ToggleAdvancedAnimation' @()|Out-Null; Pump
    $advancedPanels=$browser.Controls.Find('AnimationAdvancedPanel',$true)
    Assert 'Advanced animation controls expand when requested' ($advancedPanels.Length -eq 1 -and $advancedPanels[0].Visible)
    InvokePrivate $browser 'ToggleAdvancedAnimation' @()|Out-Null; Pump
    Assert 'Collapsed advanced animation controls do not reserve blank space' (@($browser.Controls.Find('AnimationAdvancedPanel',$true)).Count -eq 0)
    foreach($pair in @(@('data/event_lv5/chr/boss.chr','Event'),@('data/bin/btarc.nsarc > sub/model.chr','Event'),@('data/enemy/e001.gp2 > body.nsbmd','Monsters'),@('data/tmap/map01/map.nsbmd','Maps / environments'),@('data/effect/ef01.nsbmd','Effects'),@('opened/loose.bin','Unclassified'))){
        $ctx=[DqixModelContext]::new();$ctx.Source=$pair[0]
        Assert "Catalog group for $($pair[0]) is $($pair[1])" ([DqixModelCatalogGroups]::GroupOf($ctx) -eq $pair[1])
    }

    # Compact preview controls: at Jay's logical 900x567 window the default controls fit without
    # a vertical scrollbar, and every preview button stays fully visible and readable.
    $form.ClientSize=[Drawing.Size]::new(900,567); Pump
    $controls=$browser.Controls.Find('ModelControls',$true)[0]
    $controls.AutoScrollPosition=[Drawing.Point]::new(0,0); Pump
    $layoutPanel=$controls.Controls[0]
    $filtersPanel=$browser.Controls.Find('ModelFilters',$true)[0]
    $toolsPanel=$browser.Controls.Find('ModelTools',$true)[0]
    Write-Host ("Layout measurement 900x567: controls client {0}x{1}, layout {2}x{3}, filters {4}, tools {5}, scrollvisible {6}" -f $controls.ClientSize.Width,$controls.ClientSize.Height,$layoutPanel.Width,$layoutPanel.Height,$filtersPanel.Height,$toolsPanel.Height,$controls.VerticalScroll.Visible)
    Assert 'Preview controls fit without a vertical scrollbar at 900x567' (-not $controls.VerticalScroll.Visible)
    $tools=$browser.Controls.Find('ModelTools',$true)[0]
    $toolsReadable=$true
    foreach($tool in $tools.Controls){
        $inside=$controls.RectangleToClient($tools.RectangleToScreen($tool.Bounds))
        if($inside.Left -lt 0 -or $inside.Top -lt 0 -or $inside.Right -gt $controls.ClientSize.Width -or $inside.Bottom -gt $controls.ClientSize.Height){$toolsReadable=$false}
        if($tool -is [Windows.Forms.Button]){
            $preferred=$tool.GetPreferredSize([Drawing.Size]::Empty)
            if($tool.Height -lt $preferred.Height -or $tool.Width -lt $preferred.Width){$toolsReadable=$false}
            $textSize=[Windows.Forms.TextRenderer]::MeasureText($tool.Text,$tool.Font)
            if($tool.ClientSize.Height -lt $textSize.Height -or $tool.ClientSize.Width -lt $textSize.Width){$toolsReadable=$false}
        }
    }
    Assert 'Every 3D preview button is inside the visible controls panel and readable' $toolsReadable

    # Scene-thumbnail cache path budget. The owner prepared-workspace layout produced a
    # 143-char cache root, a 229-char PNG and a 266-char old-style temporary name.
    $ownerLikeCache=Join-Path $run ('c'*(143-($run.Length+1)))
    $ownerDir=Join-Path $ownerLikeCache 'scene-thumbnails'
    [IO.Directory]::CreateDirectory($ownerDir)|Out-Null
    $key=('a'*64);$png=Join-Path $ownerDir ($key+'.png')
    Assert 'Owner-like scene thumbnail cache path is at the legacy boundary' ($png.Length -eq 229)
    $oldStyle=$png+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
    Assert 'Old temporary thumbnail name exceeded MAX_PATH (reproduced budget)' ($oldStyle.Length -ge 260)
    $sample=[Drawing.Bitmap]::new(144,96)
    try {
        [void]$sample.SetPixel(0,0,[Drawing.Color]::Red)
        $write=[DqixAreaBrowser].GetMethod('WriteThumbnailCache',[Reflection.BindingFlags]'Static,Public,NonPublic')
        $write.Invoke($null,[object[]]@([object]$sample,[string]$png,[Threading.CancellationToken]::None))|Out-Null
    } finally { $sample.Dispose() }
    Assert 'Short-temp thumbnail cache write succeeds below MAX_PATH' ((Test-Path -LiteralPath $png) -and (Test-Path -LiteralPath ($png+'.sha256')))
    Assert 'Thumbnail cache write leaves no temporary file' (@(Get-ChildItem -LiteralPath $ownerDir -Filter '*.tmp').Count -eq 0)
    Assert 'Thumbnail cache hash matches the written PNG' ((Get-FileHash -LiteralPath $png).Hash.ToLowerInvariant() -ceq (Get-Content -LiteralPath ($png+'.sha256') -Raw).Trim())

    # A path that cannot fit even the PNG/sidecar budget must fail with cause-preserving text,
    # not be silently discarded or misreported as a generic GDI+ failure.
    $tooLong=Join-Path $ownerDir ('b'*250)
    $longText=$null
    $sample=[Drawing.Bitmap]::new(144,96)
    try {
        try { [void]$write.Invoke($null,[object[]]@([object]$sample,[string]$tooLong,[Threading.CancellationToken]::None)) }
        catch {
            $failure=$_.Exception
            while($failure.InnerException){$failure=$failure.InnerException}
            $longText=$failure.Message
        }
    } finally { $sample.Dispose() }
    Assert 'Over-budget thumbnail cache path reports the MAX_PATH cause' ($longText -match 'MAX_PATH' -and $longText -match 'temporary' -and $longText -notmatch 'generic error')

    # Retain the exact GDI+ cause text for the pre-fix path length (no production swallow).
    $missing=Join-Path $run 'missing-directory\thumb.png'
    $sample=[Drawing.Bitmap]::new(144,96)
    try { try { $sample.Save($missing,[Drawing.Imaging.ImageFormat]::Png) } catch { $gdi=$_.Exception.InnerException } }
    finally { $sample.Dispose() }
    $described=InvokeStatic ([DqixAreaBrowser]) 'DescribeThumbnailFailure' ([object[]]@([string]'Scene thumbnail cache write failed',[string]$oldStyle,$gdi))
    Assert 'Thumbnail failure text names stage, path length and root GDI+ exception' (
        $described -match 'Scene thumbnail cache write failed' -and $described -match '266 chars' -and
        $described -match 'MAX_PATH' -and $described -match 'ExternalException' -and $described -match 'generic error occurred in GDI\+')

    Write-Host "Checks: $script:checks"
}
finally {
    if($browser){
        try{$browser.BeginShutdown();[void]$browser.WaitForShutdown(10000);$browser.Dispose()}catch{Write-Warning "Browser shutdown: $($_.Exception.Message)"}
    }
    if($form){try{$form.Close();$form.Dispose()}catch{}}
}

