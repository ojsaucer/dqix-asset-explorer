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
function Resolve-DqixHelper([string]$Name){
    $flat=Join-Path $PSScriptRoot $Name
    if(Test-Path -LiteralPath $flat -PathType Leaf){return $flat}
    $desktop=Join-Path $PSScriptRoot 'src\DqixDesktop'
    $hit=@(Get-ChildItem -LiteralPath $desktop -Recurse -File -Filter $Name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\/](bin|obj)[\/]' } | Sort-Object FullName | Select-Object -First 1)
    if($hit.Count -gt 0){return $hit[0].FullName}
    return $flat
}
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

# The app sets compatible text rendering off once at startup (Program.cs) and is DPI aware from
# its manifest. The test measures the 100% logical layout at 96 DPI whatever the host scaling is.
# Pin the process unaware (96 DPI) before any control exists, then apply the app's text mode.
# Without both, WPF type loading switches GDI+ text metrics to the host DPI mid-run and AutoSize
# labels grow while fixed-size buttons stay at 96 DPI, which the app never does.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class DqixViewportDpi { [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr v); }'
try { [DqixViewportDpi]::SetProcessDpiAwarenessContext([IntPtr](-1))|Out-Null } catch {}
[Windows.Forms.Application]::SetCompatibleTextRenderingDefault($false)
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
foreach($name in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs')){
    $options.HelperHashes.Add($name,(Get-FileHash -LiteralPath ((Resolve-DqixHelper $name))).Hash)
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
    $part=[DqixModelPart]::new();$part.MaterialIndex=0;$part.MaterialName='synthetic';$part.HasFlatColor=$false;$part.FlatR=240;$part.FlatG=120;$part.FlatB=40;$part.DoubleSided=$true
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
    $actualBackendStatus=$browser.GpuStatus
    Write-Host ('Actual frame backend: ' + $actualBackendStatus)
    Write-Host ('Legacy RendererName diagnostic: ' + $browser.RendererName)
    $reportsDrawnBackend=$actualBackendStatus -match '(?i)(GPU|software) drew:'
    $reportsExplicitSoftwareOverride=($env:DQIX_RENDER_BACKEND -eq 'software' -and $actualBackendStatus -match '(?i)override')
    Assert 'Synthetic model reports the backend that drew the frame or the explicit software override' (($reportsDrawnBackend -or $reportsExplicitSoftwareOverride) -and $browser.SceneTriangleCount -eq 12)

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
    # the actual production RenderFrameToSurface path at the small panel size. This verifies the
    # whole fixed screen is fitted (with letterboxing), not merely a correctly-sized
    # output bitmap containing a cropped source rectangle.
    $screen=[DqixModelFrame]::new(256,192,28,32,42)
    for($y=0;$y -lt 192;$y++) { for($x=0;$x -lt 256;$x++) { if($x -lt 4 -or $x -ge 252 -or $y -lt 4 -or $y -ge 188) { $i=($y*256+$x)*4;$screen.Pixels[$i]=0;$screen.Pixels[$i+1]=0;$screen.Pixels[$i+2]=255;$screen.Pixels[$i+3]=255 } } }
    $surface.Size=[Drawing.Size]::new(180,150)
    $tinyScreen=InvokePrivate $browser 'RenderFrameToSurface' ([object[]]@($screen))
    try {
        $markerColor=[Drawing.Color]::FromArgb(255,0,0)
        Assert 'Downscaled DS frame preserves its top and bottom edges inside the panel' ($tinyScreen.GetPixel(90,7).ToArgb() -eq $markerColor.ToArgb() -and $tinyScreen.GetPixel(90,141).ToArgb() -eq $markerColor.ToArgb())
        Assert 'Downscaled DS frame preserves its left and right edges inside the panel' ($tinyScreen.GetPixel(0,75).ToArgb() -eq $markerColor.ToArgb() -and $tinyScreen.GetPixel(179,75).ToArgb() -eq $markerColor.ToArgb())
    } finally { if (-not [object]::ReferenceEquals($tinyScreen,$surface.Image)) { $tinyScreen.Dispose() } }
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
    $partTree=Field $browser 'partTree'
    $rasterField=Field $browser 'raster'
    function TreeNodeByName($nodes,[string]$Name){foreach($n in $nodes){if($n.Name -eq $Name){return $n};$found=TreeNodeByName $n.Nodes $Name;if($found){return $found}};return $null}
    Assert 'Hierarchy defaults to No selection and keeps Wireframe off' ($partTree.Nodes.Count -eq 2 -and $partTree.Nodes[0].Text -eq 'No selection' -and $partTree.Nodes[0].IsSelected -and $browser.SelectedPartIndex -eq -1 -and $rasterField.HighlightPart -eq -1 -and -not $browser.Wireframe)
    $rootNode=$partTree.Nodes[1]
    $groupParts=TreeNodeByName $partTree.Nodes 'group:parts'
    Assert 'Tree groups model, parts and nodes in stable order' ($rootNode.Text -eq 'Model: synthetic-cube' -and $rootNode.Nodes.Count -eq 2 -and $rootNode.Nodes[0].Name -eq 'group:parts' -and $rootNode.Nodes[1].Name -eq 'group:nodes' -and $groupParts.Nodes.Count -eq 2 -and $groupParts.Nodes[0].Name -eq 'part:0' -and $groupParts.Nodes[1].Name -eq 'part:1' -and $groupParts.Nodes[0].Text.Contains('synthetic') -and $groupParts.Nodes[1].Text.Contains('second'))
    $noPart=[DqixViewportProbe]::Hash($surface.Image)
    $partTree.SelectedNode=$groupParts.Nodes[0]; Pump
    Assert 'Selecting a part row highlights that part in the view' ($browser.SelectedPartIndex -eq 0 -and $browser.SelectedJointIndex -eq -1 -and $browser.SelectedPartReport().Contains('Part 0') -and $rasterField.HighlightPart -eq 0 -and [DqixViewportProbe]::Hash($surface.Image) -ne $noPart)
    $partTree.SelectedNode=$partTree.Nodes[0]; Pump
    Assert 'Choosing No selection returns the frame without a part outline' ($partTree.SelectedNode.Name -eq 'none' -and $browser.SelectedPartIndex -eq -1 -and $rasterField.HighlightPart -eq -1 -and [DqixViewportProbe]::Hash($surface.Image) -eq $noPart)
    $browser.SelectPart(1); Pump
    Assert 'Selecting a part programmatically selects its tree row' ($partTree.SelectedNode.Name -eq 'part:1' -and $browser.SelectedPartIndex -eq 1 -and $browser.SelectedPartReport().Contains('second') -and [DqixViewportProbe]::Hash($surface.Image) -ne $noPart)
    $viewWidth=$surface.ClientSize.Width;$viewHeight=$surface.ClientSize.Height
    $hit=$browser.HitPartAt([int]($viewWidth/2),[int]($viewHeight/2))
    Assert 'Viewport ray pick hits a visible synthetic part' ($hit -eq 0 -or $hit -eq 1)
    $browser.SelectPartAt([int]($viewWidth/2),[int]($viewHeight/2)); Pump
    Assert 'Clicking the view selects the matching tree row and highlight' ($browser.SelectedPartIndex -eq $hit -and $rasterField.HighlightPart -eq $hit -and $partTree.SelectedNode.Name -eq ('part:'+$hit))
    Assert 'Empty viewport pick reports no hit' ($browser.HitPartAt(1,1) -eq -1)
    $groupParts.Collapse(); Pump
    Assert 'Collapsing a parent group hides its children' ((-not $groupParts.IsExpanded) -and $groupParts.Nodes.Count -eq 2)
    InvokePrivate $browser 'Present' @($result)|Out-Null; Pump
    $groupParts2=TreeNodeByName $partTree.Nodes 'group:parts'
    $rootNode2=$partTree.Nodes[1]
    Assert 'Rebuilding the tree keeps the collapsed group state and stable order' ($groupParts2 -ne $null -and (-not $groupParts2.IsExpanded) -and $rootNode2.Nodes[0].Name -eq 'group:parts' -and $rootNode2.Nodes[1].Name -eq 'group:nodes' -and $browser.SelectedPartIndex -eq -1)
    $groupParts2.Expand(); Pump
    InvokePrivate $browser 'Present' @($result)|Out-Null; Pump
    $groupParts3=TreeNodeByName $partTree.Nodes 'group:parts'
    Assert 'Expanding a group persists across reopen too' ($groupParts3 -ne $null -and $groupParts3.IsExpanded -and $groupParts3.Nodes.Count -eq 2)
    $wireOff=[DqixViewportProbe]::Hash($surface.Image)
    $browser.Wireframe=$true; Pump
    Assert 'Wireframe lines appear only when the Wireframe option is on' ($browser.Wireframe -and [DqixViewportProbe]::Hash($surface.Image) -ne $wireOff)
    $browser.Wireframe=$false; Pump

    # Preview accuracy: textures-off keeps the pink fallback, missing verified texture stays pink,
    # flat-colour parts keep their native colour, single-sided parts cull back faces and double-sided
    # parts keep both faces, NativeAlpha below 31 gives preview opacity only with resolved material
    # evidence, and alpha surfaces are blended back-to-front.
    $rasterCamera=[DqixModelCamera]::new();$rasterCamera.Center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$rasterCamera.Radius=1;$rasterCamera.Distance=5;$rasterCamera.Yaw=0;$rasterCamera.Pitch=0
    $triOnly=[DqixModelPart]::new();$triOnly.MaterialIndex=0;$triOnly.MaterialName='textured-only';$triOnly.TexturePath='synthetic-texture.png';$triOnly.NativeAlpha=16
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$triOnly.Positions.Add($p)}
    foreach($i in @(0,1,2)){$triOnly.Indices.Add($i)}
    foreach($uv in @(@(0,0),@(1,0),@(0.5,1))){$triOnly.UV.Add([Windows.Point]::new($uv[0],$uv[1]))}
    $rasterMesh=[DqixModelMesh]::new();$rasterMesh.Parts.Add($triOnly)
    $noTexture=[Func[DqixModelPart,DqixModelTexture]]{param($x) return $null}
    $offOptions=[DqixModelRasterOptions]::new();$offOptions.DrawTextured=$false
    $offFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($offFrame,$rasterCamera,$rasterMesh.Parts,$noTexture,$offOptions,[Threading.CancellationToken]::None)
    $pink=0;$other=0
    for($i=0;$i -lt $offFrame.Pixels.Length;$i+=4){$b=$offFrame.Pixels[$i];$g=$offFrame.Pixels[$i+1];$r=$offFrame.Pixels[$i+2];if($r -eq 28 -and $g -eq 32 -and $b -eq 42){continue};if($r -eq 230 -and $g -eq 65 -and $b -eq 175){$pink++}else{$other++}}
    Assert 'Textures-off keeps the opaque pink fallback for textured parts' ($pink -gt 100 -and $other -eq 0)
    $onFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($onFrame,$rasterCamera,$rasterMesh.Parts,$noTexture,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
    $pink=0
    for($i=0;$i -lt $onFrame.Pixels.Length;$i+=4){if($onFrame.Pixels[$i+2] -eq 230 -and $onFrame.Pixels[$i+1] -eq 65 -and $onFrame.Pixels[$i] -eq 175){$pink++}}
    Assert 'Missing verified texture stays opaque pink even with NativeAlpha below 31' ($pink -gt 100)
    $triOnly.NativeAlpha=0
    $zeroPinkFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($zeroPinkFrame,$rasterCamera,$rasterMesh.Parts,$noTexture,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
    $pink=0
    for($i=0;$i -lt $zeroPinkFrame.Pixels.Length;$i+=4){if($zeroPinkFrame.Pixels[$i+2] -eq 230 -and $zeroPinkFrame.Pixels[$i+1] -eq 65 -and $zeroPinkFrame.Pixels[$i] -eq 175){$pink++}}
    Assert 'Missing verified texture stays opaque pink with NativeAlpha 0' ($pink -gt 100)
    $flatTri=[DqixModelPart]::new();$flatTri.MaterialIndex=1;$flatTri.MaterialName='flat-grey';$flatTri.HasFlatColor=$true;$flatTri.FlatR=181;$flatTri.FlatG=181;$flatTri.FlatB=181
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$flatTri.Positions.Add($p)}
    foreach($i in @(0,1,2)){$flatTri.Indices.Add($i)}
    $flatMesh=[DqixModelMesh]::new();$flatMesh.Parts.Add($flatTri)
    $flatFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($flatFrame,$rasterCamera,$flatMesh.Parts,$noTexture,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
    $nativeGrey=0;$pink=0
    for($i=0;$i -lt $flatFrame.Pixels.Length;$i+=4){if($flatFrame.Pixels[$i+2] -eq 181 -and $flatFrame.Pixels[$i+1] -eq 181 -and $flatFrame.Pixels[$i] -eq 181){$nativeGrey++};if($flatFrame.Pixels[$i+2] -eq 230 -and $flatFrame.Pixels[$i+1] -eq 65 -and $flatFrame.Pixels[$i] -eq 175){$pink++}}
    Assert 'Flat-colour part renders its native colour with no pink fallback' ($nativeGrey -gt 100 -and $pink -eq 0)
    $backTri=[DqixModelPart]::new();$backTri.MaterialIndex=2;$backTri.MaterialName='backface';$backTri.HasFlatColor=$true;$backTri.FlatR=10;$backTri.FlatG=200;$backTri.FlatB=20
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$backTri.Positions.Add($p)}
    foreach($i in @(0,2,1)){$backTri.Indices.Add($i)}
    $backMesh=[DqixModelMesh]::new();$backMesh.Parts.Add($backTri)
    $cullOptions=[DqixModelRasterOptions]::new();$cullOptions.TwoSided=$false;$cullOptions.HonorDoubleSided=$true
    $cullFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($cullFrame,$rasterCamera,$backMesh.Parts,$noTexture,$cullOptions,[Threading.CancellationToken]::None)
    $cullPixels=0
    for($i=0;$i -lt $cullFrame.Pixels.Length;$i+=4){if($cullFrame.Pixels[$i] -ne 42 -or $cullFrame.Pixels[$i+1] -ne 32 -or $cullFrame.Pixels[$i+2] -ne 28){$cullPixels++}}
    $backTri.DoubleSided=$true
    $doubleFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($doubleFrame,$rasterCamera,$backMesh.Parts,$noTexture,$cullOptions,[Threading.CancellationToken]::None)
    $doublePixels=0
    for($i=0;$i -lt $doubleFrame.Pixels.Length;$i+=4){if($doubleFrame.Pixels[$i] -ne 42 -or $doubleFrame.Pixels[$i+1] -ne 32 -or $doubleFrame.Pixels[$i+2] -ne 28){$doublePixels++}}
    Assert 'Single-sided part culls back faces and double-sided part renders both faces' ($cullPixels -eq 0 -and $doublePixels -gt 100)
    # Single-sided culling stays the rule, but a model with zero visible pixels is drawn two-sided
    # instead of vanishing (rest-view fallback).
    $backTri.DoubleSided=$false
    $fallbackOptions=[DqixModelRasterOptions]::new();$fallbackOptions.TwoSided=$false;$fallbackOptions.HonorDoubleSided=$true;$fallbackOptions.FallbackTwoSidedWhenBlank=$true
    $fallbackFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($fallbackFrame,$rasterCamera,$backMesh.Parts,$noTexture,$fallbackOptions,[Threading.CancellationToken]::None)
    $fallbackPixels=0
    for($i=0;$i -lt $fallbackFrame.Pixels.Length;$i+=4){if($fallbackFrame.Pixels[$i] -ne 42 -or $fallbackFrame.Pixels[$i+1] -ne 32 -or $fallbackFrame.Pixels[$i+2] -ne 28){$fallbackPixels++}}
    Assert 'Single-sided back-facing model renders two-sided when culling would leave zero pixels' ($fallbackPixels -gt 100)
    Assert 'Main preview raster options cull single-sided faces, honor double-sided parts and enable both blank fallbacks' ((-not $rasterField.TwoSided) -and $rasterField.HonorDoubleSided -and $rasterField.FallbackTwoSidedWhenBlank -and $rasterField.FallbackIgnoreAlphaWhenBlank)
    $thumbOptions=[DqixModelBrowser]::ThumbnailRasterOptions()
    Assert 'Thumbnail raster options use the same culling rule and enable both blank fallbacks' ((-not $thumbOptions.TwoSided) -and $thumbOptions.HonorDoubleSided -and $thumbOptions.FallbackTwoSidedWhenBlank -and $thumbOptions.FallbackIgnoreAlphaWhenBlank -and $thumbOptions.Sampling -eq [DqixModelSampling]::Nearest)
    function Count-FallbackPixels($Frame,$Options){
        $count=0
        for($i=0;$i -lt $Frame.Pixels.Length;$i+=4){if($Frame.Pixels[$i] -ne $Options.BackgroundB -or $Frame.Pixels[$i+1] -ne $Options.BackgroundG -or $Frame.Pixels[$i+2] -ne $Options.BackgroundR){$count++}}
        return $count
    }
    # Thumbnail culling fallback: the 44x44 path is blank with single-sided culling when the model
    # faces away, and renders only after the per-model two-sided retry. A model that already has
    # pixels keeps single-sided culling, so its back-facing triangle stays hidden.
    $thumbBlankOptions=[DqixModelBrowser]::ThumbnailRasterOptions(44,44);$thumbBlankOptions.FallbackTwoSidedWhenBlank=$false;$thumbBlankOptions.FallbackIgnoreAlphaWhenBlank=$false
    $thumb44Options=[DqixModelBrowser]::ThumbnailRasterOptions(44,44)
    $thumbBlankFrame=[DqixModelFrame]::new(44,44,$thumbBlankOptions.BackgroundR,$thumbBlankOptions.BackgroundG,$thumbBlankOptions.BackgroundB)
    [void][DqixModelRasterizer]::Render($thumbBlankFrame,$rasterCamera,$backMesh.Parts,$noTexture,$thumbBlankOptions,[Threading.CancellationToken]::None)
    $thumbFallbackFrame=[DqixModelFrame]::new(44,44,$thumb44Options.BackgroundR,$thumb44Options.BackgroundG,$thumb44Options.BackgroundB)
    [void][DqixModelRasterizer]::Render($thumbFallbackFrame,$rasterCamera,$backMesh.Parts,$noTexture,$thumb44Options,[Threading.CancellationToken]::None)
    Assert '44x44 thumbnail renders a culling-only blank model two-sided only through the blank fallback' ((Count-FallbackPixels $thumbBlankFrame $thumbBlankOptions) -eq 0 -and (Count-FallbackPixels $thumbFallbackFrame $thumb44Options) -gt 0)
    $frontKeep=[DqixModelPart]::new();$frontKeep.MaterialIndex=1;$frontKeep.MaterialName='front-keep';$frontKeep.HasFlatColor=$true;$frontKeep.FlatR=0;$frontKeep.FlatG=180;$frontKeep.FlatB=0
    foreach($q in @(@(-1,-1,0),@(-0.2,-1,0),@(-0.6,1,0))){$frontKeep.Positions.Add([Windows.Media.Media3D.Point3D]::new($q[0],$q[1],$q[2]))}
    foreach($i in @(0,1,2)){$frontKeep.Indices.Add($i)}
    $backKeep=[DqixModelPart]::new();$backKeep.MaterialIndex=2;$backKeep.MaterialName='back-keep';$backKeep.HasFlatColor=$true;$backKeep.FlatR=0;$backKeep.FlatG=0;$backKeep.FlatB=180
    foreach($q in @(@(1,-1,0),@(0.2,-1,0),@(0.6,1,0))){$backKeep.Positions.Add([Windows.Media.Media3D.Point3D]::new($q[0],$q[1],$q[2]))}
    foreach($i in @(0,1,2)){$backKeep.Indices.Add($i)}
    $keepMesh=[DqixModelMesh]::new();$keepMesh.Parts.Add($frontKeep);$keepMesh.Parts.Add($backKeep)
    $keepOptions=[DqixModelRasterOptions]::new();$keepOptions.TwoSided=$false;$keepOptions.HonorDoubleSided=$true;$keepOptions.FallbackTwoSidedWhenBlank=$true;$keepOptions.FallbackIgnoreAlphaWhenBlank=$true
    $keepFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($keepFrame,$rasterCamera,$keepMesh.Parts,$noTexture,$keepOptions,[Threading.CancellationToken]::None)
    $leftIndex=((32*64)+22)*4;$rightIndex=((32*64)+41)*4
    $leftShown=($keepFrame.Pixels[$leftIndex] -ne 42 -or $keepFrame.Pixels[$leftIndex+1] -ne 32 -or $keepFrame.Pixels[$leftIndex+2] -ne 28)
    $rightShown=($keepFrame.Pixels[$rightIndex] -ne 42 -or $keepFrame.Pixels[$rightIndex+1] -ne 32 -or $keepFrame.Pixels[$rightIndex+2] -ne 28)
    Assert 'Two-sided fallback never fires for a model that already has visible pixels' ($leftShown -and (-not $rightShown))
    # Material capture uses the same face rule as the main preview, including the blank fallback.
    $backTri.DoubleSided=$false
    $mcMesh=[DqixModelMesh]::new();$mcMesh.Parts.Add($backTri);$mcMesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(-1,-1,0,2,2,0.1)
    $mcSubmitted=0
    $mcSingle=[DqixModelMaterialCapture]::Render($mcMesh,0,$null,64,64,[ref]$mcSubmitted)
    $mcSinglePixels=0
    for($i=3;$i -lt $mcSingle.Pixels.Length;$i+=4){if($mcSingle.Pixels[$i] -ne 0){$mcSinglePixels++}}
    $backTri.DoubleSided=$true
    $mcDouble=[DqixModelMaterialCapture]::Render($mcMesh,0,$null,64,64,[ref]$mcSubmitted)
    $mcDoublePixels=0
    for($i=3;$i -lt $mcDouble.Pixels.Length;$i+=4){if($mcDouble.Pixels[$i] -ne 0){$mcDoublePixels++}}
    Assert 'Material capture renders a culled single-sided model two-sided and keeps double-sided faces' ($mcSinglePixels -gt 100 -and $mcDoublePixels -gt 100)
    # NativeAlpha (native 5-bit material alpha, 0..31) is preview opacity with real alpha evidence.
    # 0 hides the part (base material or BMA0 alpha); 1..30 blends only when the texture has alpha
    # texels below 255 or the part has proven HasAlpha evidence. Without evidence the part stays
    # opaque. Views with a blank-model fallback still draw an all-alpha-0 model opaque.
    function NativeCenter([int]$Alpha,[bool]$Evidence=$false,$Options=$null){
        $p=[DqixModelPart]::new();$p.MaterialIndex=5;$p.MaterialName='native-alpha';$p.HasFlatColor=$true;$p.FlatR=0;$p.FlatG=0;$p.FlatB=255;$p.NativeAlpha=$Alpha;$p.HasAlpha=$Evidence
        foreach($q in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$p.Positions.Add($q)}
        foreach($i in @(0,1,2)){$p.Indices.Add($i)}
        $m=[DqixModelMesh]::new();$m.Parts.Add($p)
        $f=[DqixModelFrame]::new(64,64,28,32,42)
        if($null -eq $Options){$Options=[DqixModelRasterOptions]::new()}
        [void][DqixModelRasterizer]::Render($f,$rasterCamera,$m.Parts,$noTexture,$Options,[Threading.CancellationToken]::None)
        $c=((32*64)+32)*4
        return @([int]$f.Pixels[$c+2],[int]$f.Pixels[$c+1],[int]$f.Pixels[$c])
    }
    $nativeOpaque=NativeCenter 31;$nativeHalf=NativeCenter 16 $true;$nativeNoEvidence=NativeCenter 16 $false;$nativeZero=NativeCenter 0 $false;$nativeZeroEvidence=NativeCenter 0 $true;$nativeHigh=NativeCenter 99;$nativeLow=NativeCenter (-5)
    $zeroFallbackOptions=[DqixModelRasterOptions]::new();$zeroFallbackOptions.TwoSided=$false;$zeroFallbackOptions.HonorDoubleSided=$true;$zeroFallbackOptions.FallbackTwoSidedWhenBlank=$true;$zeroFallbackOptions.FallbackIgnoreAlphaWhenBlank=$true
    $nativeZeroFallback=NativeCenter 0 $true $zeroFallbackOptions
    Assert 'NativeAlpha 31 keeps an opaque flat part fully opaque' ($nativeOpaque[0] -eq 0 -and $nativeOpaque[1] -eq 0 -and $nativeOpaque[2] -eq 255)
    Assert 'NativeAlpha 16 blends only with proven alpha evidence' ($nativeHalf[2] -lt 200 -and $nativeHalf[2] -gt 100 -and $nativeHalf[0] -lt 28 -and $nativeHalf[0] -gt 0)
    Assert 'NativeAlpha 16 without alpha evidence stays opaque' ($nativeNoEvidence[0] -eq 0 -and $nativeNoEvidence[1] -eq 0 -and $nativeNoEvidence[2] -eq 255)
    Assert 'NativeAlpha 0 hides the part with and without alpha evidence' ($nativeZero[0] -eq 28 -and $nativeZero[1] -eq 32 -and $nativeZero[2] -eq 42 -and $nativeZeroEvidence[0] -eq 28 -and $nativeZeroEvidence[1] -eq 32 -and $nativeZeroEvidence[2] -eq 42)
    Assert 'Alpha-0 blank fallback keeps the all-hidden model visible opaque' ($nativeZeroFallback[0] -eq 0 -and $nativeZeroFallback[1] -eq 0 -and $nativeZeroFallback[2] -eq 255)
    Assert 'NativeAlpha outside 0..31 is skipped and the part stays opaque' ($nativeHigh[0] -eq 0 -and $nativeHigh[1] -eq 0 -and $nativeHigh[2] -eq 255 -and $nativeLow[0] -eq 0 -and $nativeLow[1] -eq 0 -and $nativeLow[2] -eq 255)
    # Textured parts: texture alpha evidence allows NativeAlpha 16 to blend, NativeAlpha 0 hides,
    # and a model with real alpha 1..30 that would be fully transparent retries opaque.
    $alphaPng=Join-Path $env:TEMP ('dqix-alpha-'+[Guid]::NewGuid().ToString('N')+'.png')
    $lowAlphaPng=Join-Path $env:TEMP ('dqix-lowalpha-'+[Guid]::NewGuid().ToString('N')+'.png')
    try {
        $alphaBitmap=[Drawing.Bitmap]::new(4,4,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $ag=[Drawing.Graphics]::FromImage($alphaBitmap);$ag.Clear([Drawing.Color]::FromArgb(255,0,0,255));$ag.Dispose();$alphaBitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,255));$alphaBitmap.Save($alphaPng,[Drawing.Imaging.ImageFormat]::Png);$alphaBitmap.Dispose()
        $lowBitmap=[Drawing.Bitmap]::new(2,2,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $lg=[Drawing.Graphics]::FromImage($lowBitmap);$lg.Clear([Drawing.Color]::FromArgb(8,0,0,255));$lg.Dispose();$lowBitmap.Save($lowAlphaPng,[Drawing.Imaging.ImageFormat]::Png);$lowBitmap.Dispose()
        $alphaTexture=[DqixModelTexture]::FromFile($alphaPng)
        $lowTexture=[DqixModelTexture]::FromFile($lowAlphaPng)
        Assert 'Bound texture alpha below 255 is detected as real alpha evidence' ($alphaTexture.HasAlphaEvidence -and $lowTexture.HasAlphaEvidence)
        function TexturedNativePart([int]$Alpha,[DqixModelTexture]$Texture){
            $p=[DqixModelPart]::new();$p.MaterialIndex=6;$p.MaterialName='textured-native';$p.TexturePath='synthetic.png';$p.NativeAlpha=$Alpha
            foreach($q in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$p.Positions.Add($q)}
            foreach($i in @(0,1,2)){$p.Indices.Add($i)}
            foreach($uv in @(@(0.1,0.1),@(0.9,0.1),@(0.5,0.9))){$p.UV.Add([Windows.Point]::new($uv[0],$uv[1]))}
            $m=[DqixModelMesh]::new();$m.Parts.Add($p)
            $f=[DqixModelFrame]::new(64,64,28,32,42)
            $fn=[Func[DqixModelPart,DqixModelTexture]]{param($x) return $Texture}
            [void][DqixModelRasterizer]::Render($f,$rasterCamera,$m.Parts,$fn,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
            $c=((32*64)+32)*4
            return @([int]$f.Pixels[$c+2],[int]$f.Pixels[$c+1],[int]$f.Pixels[$c])
        }
        $texturedHalf=TexturedNativePart 16 $alphaTexture
        $texturedZero=TexturedNativePart 0 $alphaTexture
        Assert 'Textured NativeAlpha 16 blends over the background when the texture has alpha texels below 255' ($texturedHalf[2] -lt 200 -and $texturedHalf[2] -gt 100 -and $texturedHalf[0] -gt 0)
        Assert 'Textured NativeAlpha 0 hides the part instead of drawing it opaque' ($texturedZero[0] -eq 28 -and $texturedZero[1] -eq 32 -and $texturedZero[2] -eq 42)
        $lowFallback=TexturedNativePart 1 $lowTexture
        Assert 'A model that would render fully transparent falls back to opaque instead of blank' (-not ($lowFallback[0] -eq 28 -and $lowFallback[1] -eq 32 -and $lowFallback[2] -eq 42) -and $lowFallback[2] -lt 100)
    } finally {
        Remove-Item -LiteralPath $alphaPng,$lowAlphaPng -Force -ErrorAction SilentlyContinue
    }
    # Fix 2: BTA0 (UV) and BMA0 (colour/alpha) tracks on the same material both apply. The old
    # single FirstOrDefault selected the BTA0 track and dropped the BMA0 colour and alpha.
    $dual=[DqixModelPart]::new();$dual.MaterialIndex=12;$dual.MaterialName='dual-track';$dual.HasFlatColor=$true;$dual.FlatR=10;$dual.FlatG=20;$dual.FlatB=30;$dual.NativeAlpha=31;$dual.BaseNativeAlpha=31
    foreach($q in @(@(-1,-1,0),@(1,-1,0),@(0,1,0))){$dual.Positions.Add([Windows.Media.Media3D.Point3D]::new($q[0],$q[1],$q[2]))}
    foreach($i in @(0,1,2)){$dual.Indices.Add($i)}
    foreach($uv in @(@(0,0),@(1,0),@(0.5,1))){$dual.UV.Add([Windows.Point]::new($uv[0],$uv[1]))}
    $dualAddr=[DqixModelResources+Addressing]::new();$dualAddr.Width=8;$dualAddr.Height=8;$dualAddr.TransformResolved=$true;$dual.Address=$dualAddr
    $dualMesh=[DqixModelMesh]::new();$dualMesh.Parts.Add($dual)
    $uvTrack=[DqixModelMaterialTrack]::new();$uvTrack.Material='dual-track';$uvTrack.Frames=2;$uvTrack.UV=$true
    $uvChannels=New-Object 'int[][]' 5
    $uvChannels[0]=[int[]]@(4096,8192);$uvChannels[1]=[int[]]@(4096,4096);$uvChannels[2]=[int[]]@(0x10000000,0x10000000);$uvChannels[3]=[int[]]@(0,1234);$uvChannels[4]=[int[]]@(0,0)
    $uvTrack.Channels=$uvChannels
    $colourTrack=[DqixModelMaterialTrack]::new();$colourTrack.Material='dual-track';$colourTrack.Frames=2;$colourTrack.UV=$false
    $colourChannels=New-Object 'int[][]' 5
    $colourChannels[0]=[int[]]@(0x7FFF,0x7FFF);$colourChannels[1]=[int[]]@(0x7FFF,0x7FFF);$colourChannels[2]=[int[]]@(0,0);$colourChannels[3]=[int[]]@(0,0);$colourChannels[4]=[int[]]@(31,7)
    $colourTrack.Channels=$colourChannels
    $dualMesh.MaterialTracks.Add($uvTrack);$dualMesh.MaterialTracks.Add($colourTrack)
    [DqixModelSkin]::ApplyMaterialAnimation($dualMesh,1)
    Assert 'BTA0 UV and BMA0 colour/alpha tracks both apply to one material' ($dual.ApplyMaterial -and $dual.NativeAlpha -eq 7 -and $dualAddr.ScaleX -eq 8192 -and $dualAddr.TranslateX -eq 1234)
    # Fix 3: a part flagged from SBC node visibility 0 is skipped by raster and picker even when
    # the blank fallback retries are on.
    $hiddenTri=[DqixModelPart]::new();$hiddenTri.MaterialIndex=13;$hiddenTri.MaterialName='sbc-hidden';$hiddenTri.HasFlatColor=$true;$hiddenTri.FlatR=255;$hiddenTri.FlatG=0;$hiddenTri.FlatB=0;$hiddenTri.HiddenByNodeVisibility=$true
    foreach($q in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$hiddenTri.Positions.Add($q)}
    foreach($i in @(0,1,2)){$hiddenTri.Indices.Add($i)}
    $hiddenMesh=[DqixModelMesh]::new();$hiddenMesh.Parts.Add($hiddenTri)
    $hiddenFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($hiddenFrame,$rasterCamera,$hiddenMesh.Parts,$noTexture,$zeroFallbackOptions,[Threading.CancellationToken]::None)
    $hc=((32*64)+32)*4
    $hiddenCenter=@([int]$hiddenFrame.Pixels[$hc+2],[int]$hiddenFrame.Pixels[$hc+1],[int]$hiddenFrame.Pixels[$hc])
    $hiddenPick=[DqixModelPicker]::Pick($hiddenMesh.Parts,$rasterCamera,0.0,0.0,1.0,$true)
    Assert 'SBC node visibility 0 hides its part from raster and picker' ($hiddenCenter[0] -eq 28 -and $hiddenCenter[1] -eq 32 -and $hiddenCenter[2] -eq 42 -and $hiddenPick -eq -1)
    $hiddenTri.HiddenByNodeVisibility=$false
    $shownFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($shownFrame,$rasterCamera,$hiddenMesh.Parts,$noTexture,$zeroFallbackOptions,[Threading.CancellationToken]::None)
    $shownPick=[DqixModelPicker]::Pick($hiddenMesh.Parts,$rasterCamera,0.0,0.0,1.0,$true)
    Assert 'A visible part still renders and picks normally' ([int]$shownFrame.Pixels[$hc+2] -eq 255 -and [int]$shownFrame.Pixels[$hc+1] -eq 0 -and [int]$shownFrame.Pixels[$hc] -eq 0 -and $shownPick -eq 0)
    # Jay 2026-12-22: a model that renders zero pixels only because alpha transparency hides every
    # texel retries with alpha ignored (opaque RGB). Real alpha stays in use whenever any pixel
    # already shows. The main raster object is shared by rest and posed clip views, and the 44x44
    # thumbnail options carry the same blank-only fallback.
    $visibleAlphaPath=Join-Path $run 'visible-alpha.png'
    $hiddenAlphaPath=Join-Path $run 'hidden-alpha.png'
    $aBitmap=[Drawing.Bitmap]::new(2,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $aBitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,200,40,20));$aBitmap.SetPixel(1,0,[Drawing.Color]::FromArgb(0,210,30,10));$aBitmap.Save($visibleAlphaPath,[Drawing.Imaging.ImageFormat]::Png);$aBitmap.Dispose()
    $hBitmap=[Drawing.Bitmap]::new(2,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $hBitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(0,200,40,20));$hBitmap.SetPixel(1,0,[Drawing.Color]::FromArgb(0,200,40,20));$hBitmap.Save($hiddenAlphaPath,[Drawing.Imaging.ImageFormat]::Png);$hBitmap.Dispose()
    $visibleAlphaTexture=[DqixModelTexture]::FromFile($visibleAlphaPath)
    $hiddenAlphaTexture=[DqixModelTexture]::FromFile($hiddenAlphaPath)
    Assert 'Texture load keeps straight RGB under alpha 0 for the ignore-alpha fallback' ($hiddenAlphaTexture.Pixels[0] -eq 20 -and $hiddenAlphaTexture.Pixels[1] -eq 40 -and $hiddenAlphaTexture.Pixels[2] -eq 200 -and $hiddenAlphaTexture.Pixels[3] -eq 0)
    function RenderAlphaQuad([DqixModelTexture]$Texture,$Options,[int]$Size){
        $p=[DqixModelPart]::new();$p.MaterialIndex=8;$p.MaterialName='alpha-fallback';$p.TexturePath='synthetic-alpha.png';$p.HasAlpha=$true;$p.NativeAlpha=31
        foreach($q in @(@(-1,-1,0),@(1,-1,0),@(1,1,0),@(-1,1,0))){$p.Positions.Add([Windows.Media.Media3D.Point3D]::new($q[0],$q[1],$q[2]))}
        foreach($i in @(0,1,2,0,2,3)){$p.Indices.Add($i)}
        foreach($uv in @(@(0,0.5),@(1,0.5),@(1,0.5),@(0,0.5))){$p.UV.Add([Windows.Point]::new($uv[0],$uv[1]))}
        $m=[DqixModelMesh]::new();$m.Parts.Add($p)
        $f=[DqixModelFrame]::new($Size,$Size,$Options.BackgroundR,$Options.BackgroundG,$Options.BackgroundB)
        $fn=[Func[DqixModelPart,DqixModelTexture]]{param($x) return $Texture}
        [void][DqixModelRasterizer]::Render($f,$rasterCamera,$m.Parts,$fn,$Options,[Threading.CancellationToken]::None)
        return $f
    }
    function AlphaOptions([bool]$IgnoreAlphaFallback){
        $o=[DqixModelRasterOptions]::new();$o.TwoSided=$false;$o.HonorDoubleSided=$true;$o.FallbackTwoSidedWhenBlank=$true;$o.FallbackIgnoreAlphaWhenBlank=$IgnoreAlphaFallback
        return $o
    }
    $hiddenOnOptions=AlphaOptions $true;$hiddenOffOptions=AlphaOptions $false
    $hiddenOn=RenderAlphaQuad $hiddenAlphaTexture $hiddenOnOptions 64
    $hiddenOff=RenderAlphaQuad $hiddenAlphaTexture $hiddenOffOptions 64
    $hiddenCenter=((32*64)+32)*4
    $hiddenR=[int]$hiddenOn.Pixels[$hiddenCenter+2];$hiddenG=[int]$hiddenOn.Pixels[$hiddenCenter+1];$hiddenB=[int]$hiddenOn.Pixels[$hiddenCenter]
    $hiddenPixels=@()
    for($bi=0;$bi -lt $hiddenOn.Pixels.Length;$bi+=4){if($hiddenOn.Pixels[$bi] -ne 42 -or $hiddenOn.Pixels[$bi+1] -ne 32 -or $hiddenOn.Pixels[$bi+2] -ne 28){$hiddenPixels+=,@($hiddenOn.Pixels[$bi+2],$hiddenOn.Pixels[$bi+1],$hiddenOn.Pixels[$bi])}}
    $hiddenColourOk=($hiddenPixels.Count -gt 100 -and @($hiddenPixels | Where-Object { $_[0] -eq 200 -and $_[1] -eq 40 -and $_[2] -eq 20 }).Count -eq $hiddenPixels.Count)
    Assert 'Alpha-only blank model retries with alpha ignored and draws its stored opaque RGB' ((Count-FallbackPixels $hiddenOff $hiddenOffOptions) -eq 0 -and $hiddenColourOk -and $hiddenR -eq 200 -and $hiddenG -eq 40 -and $hiddenB -eq 20)
    $visibleOnOptions=AlphaOptions $true;$visibleOffOptions=AlphaOptions $false
    $visibleOn=RenderAlphaQuad $visibleAlphaTexture $visibleOnOptions 64
    $visibleOff=RenderAlphaQuad $visibleAlphaTexture $visibleOffOptions 64
    $alphaLeft=((32*64)+24)*4;$alphaRight=((32*64)+40)*4
    $leftNotBg=($visibleOn.Pixels[$alphaLeft] -ne 42 -or $visibleOn.Pixels[$alphaLeft+1] -ne 32 -or $visibleOn.Pixels[$alphaLeft+2] -ne 28)
    $rightIsBg=($visibleOn.Pixels[$alphaRight] -eq 42 -and $visibleOn.Pixels[$alphaRight+1] -eq 32 -and $visibleOn.Pixels[$alphaRight+2] -eq 28)
    Assert 'Ignore-alpha fallback never fires when real alpha leaves visible pixels' ((Count-FallbackPixels $visibleOn $visibleOnOptions) -eq (Count-FallbackPixels $visibleOff $visibleOffOptions) -and (Count-FallbackPixels $visibleOn $visibleOnOptions) -gt 0 -and $leftNotBg -and $rightIsBg)
    $thumbAlphaOff=[DqixModelBrowser]::ThumbnailRasterOptions(44,44);$thumbAlphaOff.FallbackIgnoreAlphaWhenBlank=$false
    $thumbAlphaOn=[DqixModelBrowser]::ThumbnailRasterOptions(44,44)
    $thumbHiddenOff=RenderAlphaQuad $hiddenAlphaTexture $thumbAlphaOff 44
    $thumbHiddenOn=RenderAlphaQuad $hiddenAlphaTexture $thumbAlphaOn 44
    Assert '44x44 thumbnail uses the same alpha-only blank fallback and keeps real alpha' ((Count-FallbackPixels $thumbHiddenOff $thumbAlphaOff) -eq 0 -and (Count-FallbackPixels $thumbHiddenOn $thumbAlphaOn) -gt 0 -and $thumbAlphaOn.FallbackIgnoreAlphaWhenBlank)
    Remove-Item -LiteralPath $visibleAlphaPath,$hiddenAlphaPath -Force -ErrorAction SilentlyContinue
    $alphaNear=[DqixModelPart]::new();$alphaNear.MaterialIndex=3;$alphaNear.MaterialName='alpha-near';$alphaNear.HasFlatColor=$true;$alphaNear.FlatR=0;$alphaNear.FlatG=0;$alphaNear.FlatB=255;$alphaNear.HasAlpha=$true;$alphaNear.ApplyMaterial=$true;$alphaNear.NativeAlpha=16
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0.5),[Windows.Media.Media3D.Point3D]::new(1,-1,0.5),[Windows.Media.Media3D.Point3D]::new(0,1,0.5))){$alphaNear.Positions.Add($p)}
    foreach($i in @(0,1,2)){$alphaNear.Indices.Add($i)}
    $alphaFar=[DqixModelPart]::new();$alphaFar.MaterialIndex=4;$alphaFar.MaterialName='alpha-far';$alphaFar.HasFlatColor=$true;$alphaFar.FlatR=255;$alphaFar.FlatG=0;$alphaFar.FlatB=0;$alphaFar.HasAlpha=$true;$alphaFar.ApplyMaterial=$true;$alphaFar.NativeAlpha=16
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,-0.5),[Windows.Media.Media3D.Point3D]::new(1,-1,-0.5),[Windows.Media.Media3D.Point3D]::new(0,1,-0.5))){$alphaFar.Positions.Add($p)}
    foreach($i in @(0,1,2)){$alphaFar.Indices.Add($i)}
    $alphaMesh=[DqixModelMesh]::new();$alphaMesh.Parts.Add($alphaNear);$alphaMesh.Parts.Add($alphaFar)
    $alphaFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($alphaFrame,$rasterCamera,$alphaMesh.Parts,$noTexture,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
    $center=((32*64)+32)*4
    Assert 'Alpha surfaces blend back-to-front regardless of part order' ($alphaFrame.Pixels[$center+2] -lt $alphaFrame.Pixels[$center])

    # Model filter groups use catalog/source categories, and the animations panel is opt-in.
    $combo=$browser.Controls.Find('ModelGroupFilter',$true)[0]
    Assert 'Filter by control lists every model group with All first' ($combo.Items.Count -eq [DqixModelCatalogGroups]::Names.Length -and [string]$combo.Items[0] -eq 'All' -and [string]$combo.Items[1] -eq 'Effects' -and [string]$combo.Items[2] -eq 'Characters')
    # Jay 2026-12-24: model browser filter bar and thumbnail size control.
    $allModels=@($browser.Controls.Find('AllModels',$true))
    $browserBars=@($browser.Controls.Find('ModelBrowserFilters',$true))
    $choicesControl=Field $browser 'choices'
    $gridControl=Field $browser 'modelGrid'
    $listHost=$choicesControl.Parent
    $listPane=$listHost.Parent
    $sizeBox=$browser.Controls.Find('ModelThumbnailSize',$true)[0]
    Assert 'All models button is removed from the Models browser' ($allModels.Count -eq 0)
    Assert 'Filter by options sit only at the top of the model browser pane' ($browserBars.Count -eq 1 -and $browserBars[0].Parent -eq $listPane -and $listHost.Parent -eq $listPane -and $combo.Parent -eq $browserBars[0] -and $browserBars[0].Visible -and $browserBars[0].Top -lt $listHost.Top -and $browserBars[0].Bottom -le $listHost.Top -and @($browser.Controls.Find('ModelGroupFilter',$true)).Count -eq 1)
    Assert 'Thumbnail size control sits in the browser filter bar with Small to Extra large steps' ($sizeBox -ne $null -and $sizeBox.Parent -eq $browserBars[0] -and $sizeBox.Items.Count -eq 4 -and [string]$sizeBox.Items[0] -eq 'Small' -and [string]$sizeBox.Items[3] -eq 'Extra large' -and $browser.ThumbnailSizeIndex -eq 0)
    $browser.SetGridLayout($true); Pump
    $gridControl.Items.Clear()
    for($i=0;$i -lt 40;$i++){$tileItem=[DqixTileItem]::new();$tileItem.Title=("tile-$i");$gridControl.Items.Add($tileItem)}
    $gridControl.Finish(); Pump
    $cellMethod=$gridControl.GetType().GetMethod('CellBounds',[Reflection.BindingFlags]'Instance,NonPublic')
    $reflowOk=$true;$storeOk=$true;$areaOk=$true;$columns=@();$areas=@()
    for($si=0;$si -lt $browser.ThumbnailSizeCount;$si++){
        $browser.ThumbnailSizeIndex=$si; Pump
        $gridControl.PerformLayout(); Pump
        $tileSize=$browser.ThumbnailTileSize
        $area=$gridControl.ImageArea
        $requestSize=$browser.ThumbnailRequestSize
        $clientWidth=$gridControl.ClientSize.Width
        $expectedCols=[Math]::Max(1,[int](($clientWidth-6)/($tileSize.Width+6)))
        $columns+=$expectedCols
        $areas+=("{0}x{1}" -f $area.Width,$area.Height)
        $firstRowLast=$cellMethod.Invoke($gridControl,[object[]]@([Math]::Min($gridControl.Items.Count-1,$expectedCols-1)))
        $secondRowFirst=$cellMethod.Invoke($gridControl,[object[]]@([Math]::Min($gridControl.Items.Count-1,$expectedCols)))
        if($firstRowLast.Right -gt $clientWidth -or $firstRowLast.Left -lt 0){$reflowOk=$false}
        if($expectedCols -lt $gridControl.Items.Count -and $secondRowFirst.Top -le $firstRowLast.Top){$reflowOk=$false}
        if($gridControl.TileWidth -ne $tileSize.Width -or $gridControl.TileHeight -ne $tileSize.Height){$reflowOk=$false}
        if($requestSize.Width -ne $area.Width -or $requestSize.Height -ne $area.Height){$storeOk=$false}
        if($area.Width -gt 256 -or $area.Height -gt 256 -or $area.Width -le 0 -or $area.Height -le 0){$areaOk=$false}
    }
    Write-Host ("Model grid reflow at 920x560: columns by size {0}; tile areas {1}" -f ($columns -join ','),($areas -join ','))
    Assert 'Grid reflows cleanly at each thumbnail size inside the browser pane' ($reflowOk -and $columns[0] -gt $columns[3] -and $columns[0] -ge $columns[1] -and $columns[1] -ge $columns[2] -and $columns[2] -ge $columns[3])
    Assert 'Each thumbnail size asks the thumbnail store for a tile at the needed area within the 256 px render bound' ($storeOk -and $areaOk -and $areas[0].StartsWith('102x') -and $areas[0] -ne $areas[3])
    $gridControl.Items.Clear(); $gridControl.Finish(); $browser.SetGridLayout($false); Pump
    # Grid reflow at 100/125/150% font scaling for Small and Extra large tiles.
    $scaledOk=$true
    foreach($scale in @(1.0,1.25,1.5)){
        $scaleTestForm=[Windows.Forms.Form]::new()
        $scaleTestForm.AutoScaleMode=[Windows.Forms.AutoScaleMode]::Font
        $scaleTestForm.Font=[Drawing.Font]::new('Segoe UI',[single](9*$scale))
        $scaleTestBrowser=$null
        try {
            $scaleTestBrowser=[DqixModelBrowser]::new($library,$options)
            $scaleTestBrowser.DsScreen=$false
            $scaleTestBrowser.UseSharedSearch()
            $scaleTestForm.Controls.Add($scaleTestBrowser);$scaleTestForm.Show();Pump
            $scaleTestForm.ClientSize=[Drawing.Size]::new(1100,700);Pump
            $scaleTestBrowser.SetGridLayout($true);Pump
            $sg=Field $scaleTestBrowser 'modelGrid'
            $sg.Items.Clear()
            for($i=0;$i -lt 40;$i++){$ti=[DqixTileItem]::new();$ti.Title=("scale-$i");$sg.Items.Add($ti)}
            $sg.Finish();$sg.PerformLayout();Pump
            foreach($si in @(0,3)){
                $scaleTestBrowser.ThumbnailSizeIndex=$si;Pump
                $sg.PerformLayout();Pump
                $ts=$scaleTestBrowser.ThumbnailTileSize
                $w=$sg.ClientSize.Width
                $expected=[Math]::Max(1,[int](($w-6)/($ts.Width+6)))
                $last=$cellMethod.Invoke($sg,[object[]]@([Math]::Min($sg.Items.Count-1,$expected-1)))
                $next=$cellMethod.Invoke($sg,[object[]]@([Math]::Min($sg.Items.Count-1,$expected)))
                $sa=$sg.ImageArea
                if($last.Right -gt $w -or $last.Left -lt 0 -or ($expected -lt $sg.Items.Count -and $next.Top -le $last.Top) -or $sa.Width -le 0 -or $sa.Height -le 40 -or $sa.Width -gt 256 -or $sa.Height -gt 256){$scaledOk=$false}
                if($si -eq 3){
                    $scaleBar=@($scaleTestBrowser.Controls.Find('ModelBrowserFilters',$true))[0]
                    if($scaleBar -eq $null -or -not $scaleBar.Visible -or $scaleBar.Width -lt 100){$scaledOk=$false}
                }
            }
        } finally {
            if($scaleTestBrowser){try{$scaleTestBrowser.BeginShutdown();[void]$scaleTestBrowser.WaitForShutdown(10000);$scaleTestBrowser.Dispose()}catch{}}
            try{$scaleTestForm.Close();$scaleTestForm.Dispose()}catch{}
        }
    }
    Assert 'Thumbnail grid reflows cleanly at 100/125/150% scaling with the browser filter bar visible' $scaledOk
    # Thumbnail size persistence uses the existing shell layout file.
    $layoutDir=Join-Path $run 'shell-layout-test'
    [IO.Directory]::CreateDirectory($layoutDir)|Out-Null
    $layoutSaved=[DqixShellLayout]::new();$layoutSaved.ModelThumbnailSize=2
    $savedOk=$layoutSaved.Save($layoutDir)
    $layoutRead=[DqixShellLayout]::Open($layoutDir)
    $layoutDefault=[DqixShellLayout]::Open((Join-Path $run 'no-layout-here'))
    Assert 'Shell layout saves and restores the model thumbnail size across restarts' ($savedOk -and $layoutRead.ModelThumbnailSize -eq 2 -and $layoutRead.LastError -eq $null)
    Assert 'Missing shell layout defaults to the small thumbnail size' ($layoutDefault.ModelThumbnailSize -eq 0)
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
    $stageSplit=$browser.Controls.Find('ModelStageSplit',$true)[0]
    $compactStageHeight=$stageSplit.Panel1.ClientSize.Height
    $filtersPanel=$browser.Controls.Find('ModelFilters',$true)[0]
    $toolsPanel=$browser.Controls.Find('ModelTools',$true)[0]
    Write-Host ("Layout measurement 900x567: controls client {0}x{1}, layout {2}x{3}, filters {4}, tools {5}, scrollvisible {6}" -f $controls.ClientSize.Width,$controls.ClientSize.Height,$layoutPanel.Width,$layoutPanel.Height,$filtersPanel.Height,$toolsPanel.Height,$controls.VerticalScroll.Visible)
    Assert 'Preview controls fit without a vertical scrollbar at 900x567' (-not $controls.VerticalScroll.Visible)
    $tools=$browser.Controls.Find('ModelTools',$true)[0]
    $toolsReadable=$true
    foreach($tool in $tools.Controls){
        if(!$tool.Visible){continue}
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
    $form.ClientSize=[Drawing.Size]::new(1920,1080); Pump
    $largeControls=$browser.Controls.Find('ModelControls',$true)[0]
    $largeStageSplit=$browser.Controls.Find('ModelStageSplit',$true)[0]
    Assert 'Preview controls fit without a vertical scrollbar at 1920x1080' (-not $largeControls.VerticalScroll.Visible)
    Assert 'The preview stage gains height at 1920x1080' ($largeStageSplit.Panel1.ClientSize.Height -gt $compactStageHeight)
    # Jay 2026-12-24: a separate Export preview button must not be on the Models viewer; every
    # model export uses the one top toolbar Export control. The GIF handler stays in the panel hidden.
    $visibleExports=@($tools.Controls | Where-Object { $_ -is [Windows.Forms.Button] -and $_.Visible -and $_.Text -match '(?i)export|extract' })
    Assert 'The Models viewer has no visible separate export button or export separator' (
        $visibleExports.Count -eq 0 -and @($browser.Controls.Find('ExportModelPreview',$true)).Count -eq 0 -and
        @($browser.Controls.Find('ModelExportSeparator',$true)).Count -eq 0)
    $gifButton=@($browser.Controls.Find('ExportAnimatedGif',$true))
    Assert 'The Models animated GIF export stays in the panel hidden for the top Export menu handler' (
        $gifButton.Count -eq 1 -and !$gifButton[0].Visible -and $gifButton[0].Text -eq 'Export GIF...' -and
        [DqixExportMenuCatalog]::IsPageHidden($gifButton[0].Name))
    $exportTargets=@([DqixExportMenuCatalog]::EnabledExportButtons($browser) | ForEach-Object { $_.Name })
    Assert 'The top Export menu target list keeps the Models GIF action and has no removed preview target' (
        ($exportTargets -contains 'ExportAnimatedGif') -and ($exportTargets -notcontains 'ExportModelPreview'))
    # Jay 2026-12-22 report 1: at 1350x850 with 150% font scaling the Advanced panel must span
    # the animation strip and open fully. The strip used to shrink the panel to its preferred
    # width, which wrapped the fields into a tall narrow column and let the strip/viewport clip it.
    $scaleForm=[Windows.Forms.Form]::new()
    $scaleForm.AutoScaleMode=[Windows.Forms.AutoScaleMode]::Font
    $scaleForm.Font=[Drawing.Font]::new('Segoe UI',[single]13.5)
    $scaleBrowser=$null
    try {
        $scaleBrowser=[DqixModelBrowser]::new($library,$options)
        $scaleBrowser.DsScreen=$false
        $scaleBrowser.UseSharedSearch()
        $scaleForm.Controls.Add($scaleBrowser);$scaleForm.Show();Pump
        $scaleForm.ClientSize=[Drawing.Size]::new(1350,850);Pump
        $scaleControls=$scaleBrowser.Controls.Find('ModelControls',$true)[0]
        $scaleControls.AutoScrollPosition=[Drawing.Point]::new(0,0);Pump
        $scaleLayout=$scaleControls.Controls[0]
        InvokePrivate $scaleBrowser 'ToggleAdvancedAnimation' @()|Out-Null; Pump
        $scalePanel=$scaleBrowser.Controls.Find('AnimationAdvancedPanel',$true)[0]
        $scaleStrip=$scaleLayout.GetControlFromPosition(0,1)
        $scaleTools=$scalePanel.Controls[0]
        $scaleDetails=$scalePanel.Controls[1]
        $scaleDetails.Text="Clip 'chr_0000_0000': 3 frames, 0.2 s source (0.8 s at 1x), 1 joint track(s). Smooth-sampled at inspection rate 7.5/s (source 30/s, user 1x, Normal = quarter source speed); inspect-v3 approximate timing, not certified game-time assignment."
        $scaleSample=$scaleBrowser.Controls.Find('AnimationSampleRate',$true)[0]
        $scaleSample.Text="Source rate 30/s; inspection 7.5/s"
        Pump
        $scaleLayout.PerformLayout();$scaleStrip.PerformLayout();$scalePanel.PerformLayout();$scaleControls.AutoScrollPosition=[Drawing.Point]::new(0,0);Pump
        Write-Host ("Layout measurement 1350x850@150%: controls client {0}x{1}, layout {2}x{3}, strip {4}x{5}, advanced panel {6}x{7}, advanced tools {8}x{9}, sample {10}, details {11}, vscroll {12}" -f $scaleControls.ClientSize.Width,$scaleControls.ClientSize.Height,$scaleLayout.Width,$scaleLayout.Height,$scaleStrip.Width,$scaleStrip.Height,$scalePanel.Width,$scalePanel.Height,$scaleTools.Width,$scaleTools.Height,$scaleSample.Text,$scaleDetails.Size,$scaleControls.VerticalScroll.Visible)
        Assert 'Advanced panel spans the animation strip at 1350x850@150%' ($scalePanel.Visible -and $scaleStrip.ClientSize.Width -gt 500 -and [Math]::Abs($scalePanel.Width - $scaleStrip.ClientSize.Width) -le 1)
        $panelInControls=$scaleControls.RectangleToClient($scalePanel.RectangleToScreen([Drawing.Rectangle]::new(0,0,$scalePanel.Width,$scalePanel.Height)))
        Assert 'Advanced panel opens fully inside the controls viewport at 1350x850@150%' ($panelInControls.Left -ge 0 -and $panelInControls.Top -ge 0 -and $panelInControls.Right -le $scaleControls.ClientSize.Width -and $panelInControls.Bottom -le $scaleControls.ClientSize.Height -and $panelInControls.Height -ge 150)
        $advancedOk=$true;$advancedCount=0
        foreach($field in $scaleTools.Controls){
            $advancedCount++
            $fieldScreen=$field.RectangleToScreen([Drawing.Rectangle]::new(0,0,$field.Width,$field.Height))
            $fieldInControls=$scaleControls.RectangleToClient($fieldScreen)
            if(!$field.Visible -or $fieldInControls.Left -lt 0 -or $fieldInControls.Top -lt 0 -or $fieldInControls.Right -gt $scaleControls.ClientSize.Width -or $fieldInControls.Bottom -gt $scaleControls.ClientSize.Height){$advancedOk=$false}
            $parent=$field.Parent
            while($parent -ne $null -and $parent -ne $scaleBrowser){
                $relative=$parent.RectangleToClient($fieldScreen)
                if($relative.Left -lt 0 -or $relative.Top -lt 0 -or $relative.Right -gt $parent.ClientSize.Width -or $relative.Bottom -gt $parent.ClientSize.Height){$advancedOk=$false}
                $parent=$parent.Parent
            }
            if($field -is [Windows.Forms.Label] -or $field -is [Windows.Forms.Button] -or $field -is [Windows.Forms.CheckBox]){
                $needed=[Windows.Forms.TextRenderer]::MeasureText($field.Text,$field.Font)
                if($field.ClientSize.Height -lt $needed.Height -or $field.ClientSize.Width -lt $needed.Width){$advancedOk=$false}
            }
        }
        $detailsScreen=$scaleDetails.RectangleToScreen([Drawing.Rectangle]::new(0,0,$scaleDetails.Width,$scaleDetails.Height))
        $detailsInControls=$scaleControls.RectangleToClient($detailsScreen)
        $detailsMeasured=[Windows.Forms.TextRenderer]::MeasureText($scaleDetails.Text,$scaleDetails.Font,[Drawing.Size]::new([Math]::Max(10,$scaleDetails.ClientSize.Width),0),[Windows.Forms.TextFormatFlags]::WordBreak)
        Assert 'Every Advanced field and the details text stay visible, unclipped and readable at 1350x850@150%' ($advancedCount -ge 10 -and $advancedOk -and $detailsInControls.Left -ge 0 -and $detailsInControls.Top -ge 0 -and $detailsInControls.Right -le $scaleControls.ClientSize.Width -and $detailsInControls.Bottom -le $scaleControls.ClientSize.Height -and $scaleDetails.ClientSize.Height -ge $detailsMeasured.Height - 1)
    } finally {
        if($scaleBrowser){try{$scaleBrowser.BeginShutdown();[void]$scaleBrowser.WaitForShutdown(10000);$scaleBrowser.Dispose()}catch{}}
        try{$scaleForm.Close();$scaleForm.Dispose()}catch{}
    }
    # Jay 2026-12-22 report 2: the file path label under a thumbnail must keep the whole path or
    # a fully visible ellipsis, with the text descenders inside the tile. Check 112x132 at 150%
    # font scaling and a smaller tile with the default font.
    function Test-ThumbCaption([Drawing.Font]$Font,[int]$TileW,[int]$TileH,[string]$Title){
        $gallery=[DqixTileGallery]::new()
        $gallery.Font=$Font
        $gallery.TileWidth=$TileW;$gallery.TileHeight=$TileH;$gallery.ShowSubtitles=$false
        $tile=[DqixTileItem]::new();$tile.Title=$Title
        $gallery.Items.Add($tile)
        $line=[Math]::Max(18,[Windows.Forms.TextRenderer]::MeasureText('Agjpqy',$Font).Height+1)
        $captionTop=$TileH-5-$line
        $bmp=[Drawing.Bitmap]::new($TileW,$TileH)
        $g=[Drawing.Graphics]::FromImage($bmp)
        try {
            InvokePrivate $gallery 'Draw' @($g,0,$tile,[Drawing.Rectangle]::new(0,0,$TileW,$TileH),$false)|Out-Null
            $minY=$TileH;$maxY=-1;$minX=$TileW;$maxX=-1;$count=0
            for($y=$captionTop;$y -lt $TileH-1;$y++){for($x=1;$x -lt $TileW-1;$x++){
                $p=$bmp.GetPixel($x,$y)
                if($p.R -gt 180 -and $p.G -gt 180 -and $p.B -gt 180){$count++;if($y -lt $minY){$minY=$y};if($y -gt $maxY){$maxY=$y};if($x -lt $minX){$minX=$x};if($x -gt $maxX){$maxX=$x}}
            }}
            $area=$gallery.ImageArea
            return [pscustomobject]@{Count=$count;MinX=$minX;MaxX=$maxX;MinY=$minY;MaxY=$maxY;Line=$line;CaptionTop=$captionTop;CaptionBottom=$TileH-5;AreaHeight=$area.Height;TileW=$TileW;TileH=$TileH}
        } finally { $g.Dispose();$bmp.Dispose();$gallery.Dispose() }
    }
    $bigFont=[Drawing.Font]::new('Segoe UI',[single]13.5)
    $smallFont=[Drawing.Font]::new('Segoe UI',[single]9)
    try {
        $longPath='data/enemy/e001.gp2 > body/model/gjpqy_body.nsbmd'
        $big=Test-ThumbCaption $bigFont 112 132 $longPath
        $small=Test-ThumbCaption $smallFont 112 132 $longPath
        $smallTile=Test-ThumbCaption $smallFont 84 104 $longPath
        $shortPath=Test-ThumbCaption $smallFont 112 132 'body.nsbmd'
        Write-Host ("Caption measurement 1350x850@150%: tile 112x132 font {0}pt line {1}, areaH {2}, caption top {3}..{4}, text y {5}..{6} x {7}..{8} pixels {9}" -f $bigFont.SizeInPoints,$big.Line,$big.AreaHeight,$big.CaptionTop,$big.CaptionBottom,$big.MinY,$big.MaxY,$big.MinX,$big.MaxX,$big.Count)
        Write-Host ("Caption measurement smaller: tile 84x104 font {0}pt line {1}, areaH {2}, caption top {3}..{4}, text y {5}..{6} x {7}..{8} pixels {9}" -f $smallFont.SizeInPoints,$smallTile.Line,$smallTile.AreaHeight,$smallTile.CaptionTop,$smallTile.CaptionBottom,$smallTile.MinY,$smallTile.MaxY,$smallTile.MinX,$smallTile.MaxX,$smallTile.Count)
        Assert 'Thumbnail caption descenders stay inside the tile at 1350x850@150%' ($big.Count -gt 10 -and $big.MinY -ge $big.CaptionTop -and $big.MaxY -lt ($big.CaptionBottom - 1) -and $big.MinX -ge 0 -and $big.MaxX -le ($big.TileW - 5))
        Assert 'Thumbnail caption fits the whole or ellipsized path at smaller tile sizes and default font' ($small.Count -gt 10 -and $small.MinY -ge $small.CaptionTop -and $small.MaxY -lt ($small.CaptionBottom - 1) -and $small.MaxX -le ($small.TileW - 5) -and $smallTile.Count -gt 10 -and $smallTile.MinY -ge $smallTile.CaptionTop -and $smallTile.MaxY -lt ($smallTile.CaptionBottom - 1) -and $smallTile.MaxX -le ($smallTile.TileW - 5) -and $shortPath.Count -gt 10 -and $shortPath.MaxY -lt ($shortPath.CaptionBottom - 1) -and $small.AreaHeight -gt 20 -and $smallTile.AreaHeight -gt 20)
    } finally { $bigFont.Dispose();$smallFont.Dispose() }
    # Jay 2026-12-22 report 3: thumbnails frame the model from its bind-pose outline projected on
    # screen, filling the image area with about a 5% margin instead of the old bounding-sphere fit.
    $slabPart=[DqixModelPart]::new();$slabPart.MaterialIndex=0;$slabPart.MaterialName='slab';$slabPart.HasFlatColor=$true;$slabPart.FlatR=220;$slabPart.FlatG=140;$slabPart.FlatB=60;$slabPart.DoubleSided=$true
    foreach($p in @(@(-4,-1,-0.1),@(4,-1,-0.1),@(4,1,-0.1),@(-4,1,-0.1),@(-4,-1,0.1),@(4,-1,0.1),@(4,1,0.1),@(-4,1,0.1))){$slabPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2,0,2,3,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7)){$slabPart.Indices.Add($i)}
    $slabMesh=[DqixModelMesh]::new();$slabMesh.ModelName='synthetic-slab';$slabMesh.Parts.Add($slabPart);$slabMesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(-4,-1,-0.1,8,2,0.2)
    function Measure-ThumbBounds($Camera,[int]$W,[int]$H){
        $opts=[DqixModelBrowser]::ThumbnailRasterOptions()
        $frame=[DqixModelFrame]::new($W,$H,$opts.BackgroundR,$opts.BackgroundG,$opts.BackgroundB)
        [void][DqixModelRasterizer]::Render($frame,$Camera,$slabMesh.Parts,$noTexture,$opts,[Threading.CancellationToken]::None)
        $minX=$W;$minY=$H;$maxX=-1;$maxY=-1;$count=0
        for($y=0;$y -lt $H;$y++){for($x=0;$x -lt $W;$x++){
            $i=($y*$W+$x)*4
            if($frame.Pixels[$i] -ne $opts.BackgroundB -or $frame.Pixels[$i+1] -ne $opts.BackgroundG -or $frame.Pixels[$i+2] -ne $opts.BackgroundR){
                $count++;if($x -lt $minX){$minX=$x};if($x -gt $maxX){$maxX=$x};if($y -lt $minY){$minY=$y};if($y -gt $maxY){$maxY=$y}
            }
        }}
        return [pscustomobject]@{MinX=$minX;MinY=$minY;MaxX=$maxX;MaxY=$maxY;Count=$count}
    }
    $oldCam=[DqixModelCamera]::new();$oldBounds=$slabMesh.Bounds
    $oldCam.Center=[Windows.Media.Media3D.Point3D]::new($oldBounds.X+$oldBounds.SizeX/2,$oldBounds.Y+$oldBounds.SizeY/2,$oldBounds.Z+$oldBounds.SizeZ/2)
    $oldCam.Radius=[Math]::Max(0.01,[Windows.Media.Media3D.Vector3D]::new($oldBounds.SizeX,$oldBounds.SizeY,$oldBounds.SizeZ).Length/2)
    $oldCam.Yaw=[DqixModelThumbnailRecipe]::CanonicalYaw;$oldCam.Pitch=[DqixModelThumbnailRecipe]::CanonicalPitch;$oldCam.Fit(1.0)
    $oldBox=Measure-ThumbBounds $oldCam 102 102
    $newCam=[DqixModelThumbnailFraming]::Frame($slabMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,102,102)
    $newBox=Measure-ThumbBounds $newCam 102 102
    $listCam=[DqixModelThumbnailFraming]::Frame($slabMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $listBox=Measure-ThumbBounds $listCam 44 44
    $wideCam=[DqixModelThumbnailFraming]::Frame($slabMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,102,82)
    $wideBox=Measure-ThumbBounds $wideCam 102 82
    $oldW=$oldBox.MaxX-$oldBox.MinX+1;$newW=$newBox.MaxX-$newBox.MinX+1
    $tightTolerance=[Math]::Max(2,[Math]::Ceiling(102*0.03))
    $left=$newBox.MinX;$right=101-$newBox.MaxX;$top=$newBox.MinY;$bottom=101-$newBox.MaxY
    $verticalTight=($newBox.MaxY-$newBox.MinY) -ge ($newBox.MaxX-$newBox.MinX)
    Write-Host ("Thumbnail framing measurement 102x102: old box {0} px wide, new box x {1}..{2} y {3}..{4} margins L{5} R{6} T{7} B{8}; list 44x44 margins L{9} R{10} T{11} B{12}; wide 102x82 margins L{13} R{14} T{15} B{16}" -f $oldW,$newBox.MinX,$newBox.MaxX,$newBox.MinY,$newBox.MaxY,$left,$right,$top,$bottom,$listBox.MinX,(43-$listBox.MaxX),$listBox.MinY,(43-$listBox.MaxY),$wideBox.MinX,(101-$wideBox.MaxX),$wideBox.MinY,(81-$wideBox.MaxY))
    Assert 'Thumbnail framing fills the 102x102 tile from the projected outline with about 5% margin' ($newBox.Count -gt 100 -and $newW -gt ($oldW+3) -and $left -ge 3 -and $right -ge 3 -and $top -ge 3 -and $bottom -ge 3 -and (($verticalTight -and [Math]::Abs($top-5) -le $tightTolerance -and [Math]::Abs($bottom-5) -le $tightTolerance) -or ((-not $verticalTight) -and [Math]::Abs($left-5) -le $tightTolerance -and [Math]::Abs($right-5) -le $tightTolerance)))
    Assert 'Thumbnail framing keeps the 5% margin on the 44x44 list image and 102x82 tile area' ($listBox.Count -gt 20 -and $listBox.MinX -ge 1 -and (43-$listBox.MaxX) -ge 1 -and $listBox.MinY -ge 1 -and (43-$listBox.MaxY) -ge 1 -and ([Math]::Min($listBox.MinX,(43-$listBox.MaxX)) -le 3) -and $wideBox.Count -gt 100 -and $wideBox.MinX -ge 3 -and (101-$wideBox.MaxX) -ge 3 -and $wideBox.MinY -ge 2 -and (81-$wideBox.MaxY) -ge 2)
    # Jay 2026-12-22 audit defect 3: the 44x44 list image supersamples thin or large models
    # instead of point-sampling past them and leaving a blank thumbnail.
    $thinPart=[DqixModelPart]::new();$thinPart.MaterialIndex=0;$thinPart.MaterialName='thin';$thinPart.HasFlatColor=$true;$thinPart.FlatR=220;$thinPart.FlatG=140;$thinPart.FlatB=60;$thinPart.DoubleSided=$true
    foreach($p in @(@(-6,-500,0),@(6,-500,0),@(6,500,0),@(-6,500,0))){$thinPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2,0,2,3)){$thinPart.Indices.Add($i)}
    $thinMesh=[DqixModelMesh]::new();$thinMesh.ModelName='synthetic-thin';$thinMesh.Parts.Add($thinPart);$thinMesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(-6,-500,0,12,1000,0)
    $thinCam=[DqixModelThumbnailFraming]::Frame($thinMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $listOptions=[DqixModelBrowser]::ThumbnailRasterOptions(44,44)
    $gridOptions=[DqixModelBrowser]::ThumbnailRasterOptions(102,102)
    function Count-ThinPixels($Options){
        $frame=[DqixModelFrame]::new(44,44,$Options.BackgroundR,$Options.BackgroundG,$Options.BackgroundB)
        [void][DqixModelRasterizer]::Render($frame,$thinCam,$thinMesh.Parts,$noTexture,$Options,[Threading.CancellationToken]::None)
        $count=0
        for($i=0;$i -lt $frame.Pixels.Length;$i+=4){if($frame.Pixels[$i] -ne $Options.BackgroundB -or $frame.Pixels[$i+1] -ne $Options.BackgroundG -or $frame.Pixels[$i+2] -ne $Options.BackgroundR){$count++}}
        return $count
    }
    $pointOptions=[DqixModelBrowser]::ThumbnailRasterOptions(44,44);$pointOptions.Supersample=1
    $pointPixels=Count-ThinPixels $pointOptions
    $superPixels=Count-ThinPixels $listOptions
    Assert 'List thumbnail raster options supersample the 44x44 image and leave grid tiles at 1x' ($listOptions.Supersample -eq 6 -and $gridOptions.Supersample -eq 1 -and $pointPixels -eq 0 -and $superPixels -gt 0)

    # Jay 2026-12-22 audit defect 5: tiny extents must not use a 0.01 camera floor, and
    # far outlier vertices must not shrink the visible mesh below one pixel.
    $tinyPart=[DqixModelPart]::new();$tinyPart.MaterialIndex=0;$tinyPart.MaterialName='tiny';$tinyPart.HasFlatColor=$true;$tinyPart.FlatR=220;$tinyPart.FlatG=140;$tinyPart.FlatB=60;$tinyPart.DoubleSided=$true
    foreach($p in @(@(0,0,1.5),@(0.00000565,0,1.5),@(0.00000565,0.00000565,1.5),@(0,0.00000565,1.5))){$tinyPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2,0,2,3)){$tinyPart.Indices.Add($i)}
    $tinyMesh=[DqixModelMesh]::new();$tinyMesh.ModelName='synthetic-tiny';$tinyMesh.Parts.Add($tinyPart);$tinyMesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(0,0,1.5,0.00000565,0.00000565,0)
    $tinyCenter=[Windows.Media.Media3D.Point3D]::new(0,0,0);$tinyRadius=0.0
    [DqixModelCameraBounds]::Fit($tinyMesh,[ref]$tinyCenter,[ref]$tinyRadius)
    $tinyCamera=[DqixModelCamera]::new();$tinyCamera.Center=$tinyCenter;$tinyCamera.Radius=$tinyRadius;$tinyCamera.Yaw=0.5;$tinyCamera.Pitch=0.15;$tinyCamera.Fit(256.0/192)
    $tinyFrame=[DqixModelFrame]::new(256,192,28,32,42)
    [void][DqixModelRasterizer]::Render($tinyFrame,$tinyCamera,$tinyMesh.Parts,$noTexture,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
    $tinyPixels=0;for($i=0;$i -lt $tinyFrame.Pixels.Length;$i+=4){if($tinyFrame.Pixels[$i] -ne 42 -or $tinyFrame.Pixels[$i+1] -ne 32 -or $tinyFrame.Pixels[$i+2] -ne 28){$tinyPixels++}}
    $tinyListCam=[DqixModelThumbnailFraming]::Frame($tinyMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $tinyListFrame=[DqixModelFrame]::new(44,44,$listOptions.BackgroundR,$listOptions.BackgroundG,$listOptions.BackgroundB)
    [void][DqixModelRasterizer]::Render($tinyListFrame,$tinyListCam,$tinyMesh.Parts,$noTexture,$listOptions,[Threading.CancellationToken]::None)
    $tinyListPixels=0;for($i=0;$i -lt $tinyListFrame.Pixels.Length;$i+=4){if($tinyListFrame.Pixels[$i] -ne $listOptions.BackgroundB -or $tinyListFrame.Pixels[$i+1] -ne $listOptions.BackgroundG -or $tinyListFrame.Pixels[$i+2] -ne $listOptions.BackgroundR){$tinyListPixels++}}
    Assert 'Tiny geometry keeps its real camera radius and renders in full and list views' ($tinyRadius -lt 0.01 -and $tinyRadius -gt 0.000001 -and $tinyPixels -gt 0 -and $tinyListPixels -gt 0)
    $outlierPart=[DqixModelPart]::new();$outlierPart.MaterialIndex=0;$outlierPart.MaterialName='outlier';$outlierPart.HasFlatColor=$true;$outlierPart.FlatR=220;$outlierPart.FlatG=140;$outlierPart.FlatB=60;$outlierPart.DoubleSided=$true
    foreach($p in @(@(-1,-1,0),@(1,-1,0),@(1,1,0),@(-1,1,0))){$outlierPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($gy in @(-0.75,-0.5,-0.25,0,0.25,0.5,0.75)){foreach($gx in @(-0.75,-0.5,-0.25,0,0.25,0.5)){$outlierPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($gx,$gy,0))}}
    foreach($p in @(@(65000,65000,65000),@(65002,65000,65000),@(65002,65002,65000),@(65000,65002,65000))){$outlierPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2,0,2,3,46,47,48,46,48,49)){$outlierPart.Indices.Add($i)}
    $outlierMesh=[DqixModelMesh]::new();$outlierMesh.ModelName='synthetic-outlier';$outlierMesh.Parts.Add($outlierPart);$outlierMesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(-1,-1,0,65003,65003,65000)
    $outlierCenter=[Windows.Media.Media3D.Point3D]::new(0,0,0);$outlierRadius=0.0
    [DqixModelCameraBounds]::Fit($outlierMesh,[ref]$outlierCenter,[ref]$outlierRadius)
    $outlierCamera=[DqixModelCamera]::new();$outlierCamera.Center=$outlierCenter;$outlierCamera.Radius=$outlierRadius;$outlierCamera.Yaw=0.5;$outlierCamera.Pitch=0.15;$outlierCamera.Fit(256.0/192)
    $outlierFrame=[DqixModelFrame]::new(256,192,28,32,42)
    [void][DqixModelRasterizer]::Render($outlierFrame,$outlierCamera,$outlierMesh.Parts,$noTexture,[DqixModelRasterOptions]::new(),[Threading.CancellationToken]::None)
    $outlierPixels=0;for($i=0;$i -lt $outlierFrame.Pixels.Length;$i+=4){if($outlierFrame.Pixels[$i] -ne 42 -or $outlierFrame.Pixels[$i+1] -ne 32 -or $outlierFrame.Pixels[$i+2] -ne 28){$outlierPixels++}}
    Assert 'Outlier vertices are ignored by camera bounds and the regular mesh renders' ([Math]::Abs($outlierCenter.X) -lt 0.01 -and [Math]::Abs($outlierCenter.Y) -lt 0.01 -and $outlierRadius -lt 10 -and $outlierRadius -gt 1 -and $outlierPixels -gt 0)

    # Zoom range and anchoring (Jay 2026-12-24): the camera reaches 0.02x the model radius
    # instead of the old 1.1x limit (55x closer) while the far limit stays 20x. Zoom is anchored
    # on the point under the cursor or on the selected part, the near plane shrinks at close range
    # so nearby parts do not clip, and Reset returns to the whole model.
    $zoomCam=[DqixModelCamera]::new();$zoomCam.Center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$zoomCam.Radius=1;$zoomCam.Distance=3;$zoomCam.Yaw=0;$zoomCam.Pitch=0
    Assert 'Normal view keeps the original near plane (1% of radius) and far plane' ((Near $zoomCam.Near 0.01 1e-9) -and (Near $zoomCam.Far 100 1e-9))
    for($i=0;$i -lt 60;$i++){$zoomCam.ZoomAround($zoomCam.Center,0.85)}
    Assert 'Model viewer close zoom reaches 0.02x model radius instead of the old 1.1x limit' (Near $zoomCam.Distance 0.02 1e-9)
    Assert 'Close zoom near plane shrinks to 1% of camera distance' ((Near $zoomCam.Near 0.0002 1e-12) -and $zoomCam.Near -lt $zoomCam.Distance)
    for($i=0;$i -lt 100;$i++){$zoomCam.ZoomAround($zoomCam.Center,1.15)}
    Assert 'Zoom out limit stays 20x model radius' (Near $zoomCam.Distance 20 1e-9)
    # A flat triangle 0.008 from the eye would be clipped entirely by the old fixed 0.01 near
    # plane; at close zoom the shrunken near plane keeps it visible.
    $nearPart=[DqixModelPart]::new();$nearPart.MaterialIndex=0;$nearPart.MaterialName='near-part';$nearPart.HasFlatColor=$true;$nearPart.FlatR=10;$nearPart.FlatG=220;$nearPart.FlatB=60;$nearPart.DoubleSided=$true
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-0.002,0,0.012),[Windows.Media.Media3D.Point3D]::new(0.002,0,0.012),[Windows.Media.Media3D.Point3D]::new(0,0.002,0.012))){$nearPart.Positions.Add($p)}
    foreach($i in @(0,1,2)){$nearPart.Indices.Add($i)}
    $nearMesh=[DqixModelMesh]::new();$nearMesh.Parts.Add($nearPart)
    $closeCam=[DqixModelCamera]::new();$closeCam.Center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$closeCam.Radius=1;$closeCam.Distance=0.02;$closeCam.Yaw=0;$closeCam.Pitch=0
    $nearOptions=[DqixModelRasterOptions]::new();$nearOptions.TwoSided=$true
    $nearFrame=[DqixModelFrame]::new(64,64,28,32,42)
    [void][DqixModelRasterizer]::Render($nearFrame,$closeCam,$nearMesh.Parts,$noTexture,$nearOptions,[Threading.CancellationToken]::None)
    $nearPixels=0
    for($i=0;$i -lt $nearFrame.Pixels.Length;$i+=4){if($nearFrame.Pixels[$i+2] -eq 10 -and $nearFrame.Pixels[$i+1] -eq 220 -and $nearFrame.Pixels[$i] -eq 60){$nearPixels++}}
    Assert 'Close zoom near plane keeps a part 0.008 from the eye visible (old near 0.01 clipped it)' ($nearPixels -gt 10)
    function ZoomProbeNdc($ProbeCam,$ProbePoint,[double]$ProbeAspect){
        $probeEye=$ProbeCam.Position;$probeFwd=$ProbeCam.Center-$probeEye
        if($probeFwd.LengthSquared -lt 1e-18){$probeFwd=[Windows.Media.Media3D.Vector3D]::new(0,0,-1)}else{$probeFwd.Normalize()}
        $probeRight=[Windows.Media.Media3D.Vector3D]::CrossProduct($probeFwd,[Windows.Media.Media3D.Vector3D]::new(0,1,0));$probeRight.Normalize()
        $probeUp=[Windows.Media.Media3D.Vector3D]::CrossProduct($probeRight,$probeFwd);$probeUp.Normalize()
        $probeQ=$ProbePoint-$probeEye;$probeDepth=$probeQ.X*$probeFwd.X+$probeQ.Y*$probeFwd.Y+$probeQ.Z*$probeFwd.Z
        $probeTan=[Math]::Tan($ProbeCam.FieldOfView*[Math]::PI/360.0)
        return @((($probeQ.X*$probeRight.X+$probeQ.Y*$probeRight.Y+$probeQ.Z*$probeRight.Z)/($ProbeAspect*$probeTan*$probeDepth)),(($probeQ.X*$probeUp.X+$probeQ.Y*$probeUp.Y+$probeQ.Z*$probeUp.Z)/($probeTan*$probeDepth)))
    }
    $surface.Size=[Drawing.Size]::new(640,480)
    InvokePrivate $browser 'RelayoutSurface' @()|Out-Null
    $browser.SelectPart(-1);$browser.ResetCamera();Pump
    $homeCam=$browser.CurrentCamera
    Assert 'Reset fits the whole model with the original near plane' ($homeCam.Distance -gt $homeCam.Radius -and (Near $homeCam.Near ($homeCam.Radius*0.01) 1e-9))
    $browser.Zoom(0.85);Pump
    $inCam=$browser.CurrentCamera
    Assert 'Zoom in button step scales the camera distance by 0.85 at the view centre' (Near $inCam.Distance ($homeCam.Distance*0.85) 1e-6)
    $browser.Zoom(1.15);Pump
    Assert 'Zoom out button step scales the camera distance by 1.15' (Near $browser.CurrentCamera.Distance ($inCam.Distance*1.15) 1e-6)
    for($i=0;$i -lt 40;$i++){$browser.Zoom(0.85)}
    Pump
    $minCam=$browser.CurrentCamera
    Assert 'Browser zoom reaches the new 0.02x radius close limit' ((Near $minCam.Distance ($homeCam.Radius*0.02) 1e-9) -and $minCam.Near -lt $minCam.Distance)
    for($i=0;$i -lt 60;$i++){$browser.Zoom(1.15)}
    Pump
    Assert 'Browser zoom out reaches the 20x radius far limit' (Near $browser.CurrentCamera.Distance ($homeCam.Radius*20) 1e-9)
    $browser.ResetCamera();Pump
    Assert 'Reset restores the whole-model camera after close zoom' ((Near $browser.CurrentCamera.Distance $homeCam.Distance 1e-6) -and (Near $browser.CurrentCamera.Center.X $homeCam.Center.X 1e-9) -and (Near $browser.CurrentCamera.Center.Y $homeCam.Center.Y 1e-9) -and (Near $browser.CurrentCamera.Center.Z $homeCam.Center.Z 1e-9))
    # Mouse wheel step (the software surface wheel handler calls ZoomAt with the event pixel).
    $wheelBefore=$browser.CurrentCamera
    $browser.ZoomAt(0.85,100,100);Pump
    $wheelAfter=$browser.CurrentCamera
    Assert 'Wheel step at a surface pixel zooms in about that pixel' ((Near $wheelAfter.Distance ($wheelBefore.Distance*0.85) 1e-6) -and (([Math]::Abs($wheelAfter.Center.X-$wheelBefore.Center.X)+[Math]::Abs($wheelAfter.Center.Y-$wheelBefore.Center.Y)+[Math]::Abs($wheelAfter.Center.Z-$wheelBefore.Center.Z)) -gt 1e-9))
    $browser.SelectPart(-1);$browser.ResetCamera();Pump
    $homeAgain=$browser.CurrentCamera
    $wx=0;$wy=0;$found=$false
    for($yy=180;$yy -le 320 -and -not $found;$yy+=10){for($xx=380;$xx -le 560 -and -not $found;$xx+=10){if($browser.HitPartAt($xx,$yy) -ge 0){$wx=$xx;$wy=$yy;$found=$true}}}
    Assert 'Cursor zoom check finds a visible part pixel' $found
    $vw=[double]$surface.ClientSize.Width;$vh=[double]$surface.ClientSize.Height
    $ndcX=($wx/$vw)*2.0-1.0;$ndcY=1.0-($wy/$vh)*2.0;$aspect=$vw/$vh
    $picked=[Windows.Media.Media3D.Point3D]::new(0,0,0)
    $pickIndex=[DqixModelPicker]::PickPoint($browser.CurrentResult.Mesh.Parts,$homeAgain,$ndcX,$ndcY,$aspect,$false,[ref]$picked)
    Assert 'Cursor pixel picks a model point to anchor the zoom' ($pickIndex -ge 0)
    $proj0=ZoomProbeNdc $homeAgain $picked $aspect
    Assert 'Picked cursor point starts under the cursor pixel' ((Near $proj0[0] $ndcX 1e-5) -and (Near $proj0[1] $ndcY 1e-5))
    $browser.ZoomAt(0.8,$wx,$wy);Pump
    $stepCam=$browser.CurrentCamera
    $l1Before=[Math]::Abs($homeAgain.Center.X-$picked.X)+[Math]::Abs($homeAgain.Center.Y-$picked.Y)+[Math]::Abs($homeAgain.Center.Z-$picked.Z)
    $l1After=[Math]::Abs($stepCam.Center.X-$picked.X)+[Math]::Abs($stepCam.Center.Y-$picked.Y)+[Math]::Abs($stepCam.Center.Z-$picked.Z)
    Assert 'Wheel zoom step moves closer about the cursor anchor' ((Near $stepCam.Distance ($homeAgain.Distance*0.8) 1e-6) -and (Near $l1After ($l1Before*0.8) 1e-6))
    for($i=0;$i -lt 24;$i++){$browser.ZoomAt(0.8,$wx,$wy)}
    Pump
    $deepCam=$browser.CurrentCamera
    $proj1=ZoomProbeNdc $deepCam $picked $aspect
    Assert 'Repeated cursor zoom reaches 0.02x radius and keeps the anchor on the same pixel' ((Near $deepCam.Distance ($homeAgain.Radius*0.02) 1e-9) -and (Near $proj0[0] $ndcX 1e-5) -and (Near $proj1[0] $ndcX 1e-5) -and (Near $proj1[1] $ndcY 1e-5))
    $deepHit=$browser.HitPartAt($wx,$wy)
    $deepPixel=$surface.Image.GetPixel($wx,$wy)
    Assert 'Deep zoom keeps the cursor part picked and drawn instead of clipped blank' ($deepHit -ge 0 -and -not ($deepPixel.R -eq 28 -and $deepPixel.G -eq 32 -and $deepPixel.B -eq 42))
    $browser.ResetCamera();$browser.SelectPart(1);Pump
    $selBefore=$browser.CurrentCamera
    $selAnchor=[Windows.Media.Media3D.Point3D]::new(1.0,0.0,0.5)
    $projBefore=ZoomProbeNdc $selBefore $selAnchor $aspect
    $browser.Zoom(0.85);Pump
    $selAfter=$browser.CurrentCamera
    $projAfter=ZoomProbeNdc $selAfter $selAnchor $aspect
    $dBefore=[Math]::Sqrt(($selBefore.Center.X-$selAnchor.X)*($selBefore.Center.X-$selAnchor.X)+($selBefore.Center.Y-$selAnchor.Y)*($selBefore.Center.Y-$selAnchor.Y)+($selBefore.Center.Z-$selAnchor.Z)*($selBefore.Center.Z-$selAnchor.Z))
    $dAfter=[Math]::Sqrt(($selAfter.Center.X-$selAnchor.X)*($selAfter.Center.X-$selAnchor.X)+($selAfter.Center.Y-$selAnchor.Y)*($selAfter.Center.Y-$selAnchor.Y)+($selAfter.Center.Z-$selAnchor.Z)*($selAfter.Center.Z-$selAnchor.Z))
    Assert 'Zoom buttons anchor on the selected part and keep it on the same pixel' ((Near $selAfter.Distance ($selBefore.Distance*0.85) 1e-6) -and (Near $dAfter ($dBefore*0.85) 1e-6) -and (Near $projAfter[0] $projBefore[0] 1e-5) -and (Near $projAfter[1] $projBefore[1] 1e-5))
    $browser.SelectPart(-1);$browser.ResetCamera();Pump
    for($i=0;$i -lt 12;$i++){$browser.Zoom(0.85)}
    Pump
    $panBefore=$browser.CurrentCamera
    $browser.Pan(40,-30);Pump
    $panAfter=$browser.CurrentCamera
    Assert 'Drag pan still moves the view centre after close zoom' ((Near $panAfter.Distance $panBefore.Distance 1e-9) -and (([Math]::Abs($panAfter.Center.X-$panBefore.Center.X)+[Math]::Abs($panAfter.Center.Y-$panBefore.Center.Y)+[Math]::Abs($panAfter.Center.Z-$panBefore.Center.Z)) -gt 1e-9))
    $browser.ResetCamera();Pump
    $resetCam=$browser.CurrentCamera
    Assert 'Reset returns to the whole-model camera after close zoom and pan' ((Near $resetCam.Distance $homeCam.Distance 1e-6) -and (Near $resetCam.Center.X $homeCam.Center.X 1e-9) -and (Near $resetCam.Center.Y $homeCam.Center.Y 1e-9) -and (Near $resetCam.Center.Z $homeCam.Center.Z 1e-9) -and (Near $resetCam.Radius $homeCam.Radius 1e-9) -and (Near $resetCam.Yaw 0.5 1e-9) -and (Near $resetCam.Pitch 0.15 1e-9))
    $browser.SelectPart(-1)
    # Animation controls: no-clip models say so plainly; clips list, play, pause, stop, scrub and reset to bind pose.
    InvokePrivate $browser 'PrepareAnimation' @()|Out-Null; Pump
    $noClips=$browser.Controls.Find('AnimationNoClips',$true)[0]
    $clipCombo=$browser.Controls.Find('AnimationClip',$true)[0]
    $playButton=$browser.Controls.Find('PlayAnimation',$true)[0]
    $stopButton=$browser.Controls.Find('StopAnimation',$true)[0]
    $resetButton=$browser.Controls.Find('ResetBindPose',$true)[0]
    $scrub=$browser.Controls.Find('AnimationScrub',$true)[0]
    $normalSpeed=$browser.Controls.Find('NormalAnimation',$true)[0]
    $fasterSpeed=$browser.Controls.Find('FasterAnimation',$true)[0]
    $fastestSpeed=$browser.Controls.Find('FastestAnimation',$true)[0]
    $quickestSpeed=$browser.Controls.Find('QuickestAnimation',$true)[0]
    $speedReadout=(Field $browser 'animationSpeed')
    $animDetails=(Field $browser 'animationDetails')
    Assert 'No-clip model states plainly that there are no animation clips' ($noClips.Visible -and $noClips.Text -eq 'No animation clips for this model.' -and (-not $clipCombo.Visible) -and (-not $playButton.Enabled) -and (-not $stopButton.Enabled) -and (-not $resetButton.Enabled) -and (-not $scrub.Enabled))
    Assert 'Animation strip stays enabled instead of looking broken when there are no clips' ($browser.Controls.Find('AnimationAdvancedPanel',$true).Length -eq 0 -and $playButton.Enabled -eq $false)

    $animPart=[DqixModelPart]::new();$animPart.MaterialIndex=0;$animPart.MaterialName='animated';$animPart.HasFlatColor=$true;$animPart.FlatR=200;$animPart.FlatG=120;$animPart.FlatB=80;$animPart.DoubleSided=$true
    foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$animPart.Positions.Add($p)}
    foreach($i in @(0,1,2)){$animPart.Indices.Add($i)}
    $animMesh=[DqixModelMesh]::new();$animMesh.ModelName='synthetic-anim';$animMesh.Parts.Add($animPart)
    $animMesh.Bounds=[Windows.Media.Media3D.Rect3D]::new(-1,-1,0,2,2,0.1)
    $animMesh.JointNames.Add('root');$animMesh.Joints=1
    $animMesh.JointParent=[int[]]@(-1)
    $bindPoints=[Collections.Generic.List[Windows.Media.Media3D.Point3D]]::new()
    foreach($p in $animPart.Positions){$bindPoints.Add($p)}
    $animMesh.BindPositions=$bindPoints.ToArray()
    $identity=[Windows.Media.Media3D.Matrix3D]::Identity
    $animMesh.JointRestLocal=[Windows.Media.Media3D.Matrix3D[]]@($identity)
    $animMesh.JointStaticAbove=[Windows.Media.Media3D.Matrix3D[]]@($identity)
    $animMesh.JointInverseBind=[Windows.Media.Media3D.Matrix3D[]]@($identity)
    $animMesh.InfluenceCount=[int[]]@(1,1,1)
    $animMesh.InfluenceJoint=New-Object 'int[]' 15
    $animMesh.InfluenceWeight=[double[]]@(1,0,0,0,0,1,0,0,0,0,1,0,0,0,0)
    $animClip=[DqixModelClip]::new();$animClip.Name='test-clip';$animClip.Duration=0.2
    $animTrack=[DqixModelJointTrack]::new();$animTrack.Joint=0;$animTrack.Times=[double[]]@(0,0.1,0.2)
    $m0=[Windows.Media.Media3D.Matrix3D]::Identity
    $m1=[Windows.Media.Media3D.Matrix3D]::Identity;$m1.OffsetX=0.25
    $m2=[Windows.Media.Media3D.Matrix3D]::Identity;$m2.OffsetX=0.5
    $animTrack.Frames=[Windows.Media.Media3D.Matrix3D[]]@($m0,$m1,$m2)
    $animClip.Tracks.Add($animTrack);$animMesh.Clips.Add($animClip)
    $animResult=[DqixModelResult]::new();$animResult.Mesh=$animMesh;$animResult.ContextId='synthetic:anim';$animResult.CacheKey='synthetic:anim'
    $browser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($browser,$animResult)
    InvokePrivate $browser 'Present' @($animResult)|Out-Null
    InvokePrivate $browser 'PrepareAnimation' @()|Out-Null; Pump
    $partTree=Field $browser 'partTree'
    $groupNodes=TreeNodeByName $partTree.Nodes 'group:nodes'
    Assert 'Animation clip is listed and the control strip is ready to use' ($clipCombo.Visible -and $clipCombo.Items.Count -eq 2 -and (-not $noClips.Visible) -and $browser.Clips.Count -eq 1 -and $groupNodes.Nodes.Count -eq 1 -and $groupNodes.Nodes[0].Name -eq 'node:0' -and $groupNodes.Nodes[0].Text -eq 'Node 0: root [node] parent: none (root)')
    Assert 'First animation clip is the default when the model has a clip' ($clipCombo.SelectedIndex -eq 1 -and $browser.AnimationFrame -eq 0 -and (-not $browser.IsAnimating) -and $playButton.Enabled -and $resetButton.Enabled)
    Assert 'Rest pose is the default only when the model has no clip' ($clipCombo.Items[0] -eq 'Rest pose (no clip)')
    $noJoint=[DqixViewportProbe]::Hash($surface.Image)
    $groupNodes.Expand(); Pump
    $partTree.SelectedNode=$groupNodes.Nodes[0]; Pump
    Assert 'Selecting a skeleton node row marks that node and reports its parent' ($browser.SelectedJointIndex -eq 0 -and $browser.SelectedPartIndex -eq -1 -and $browser.SelectedJointReport().Contains('Node 0 (root)') -and $browser.SelectedJointReport().Contains('parent none (root)') -and (Field $browser 'raster').MarkerLines.Count -eq 3 -and [DqixViewportProbe]::Hash($surface.Image) -ne $noJoint)
    $browser.SelectJoint(-1); Pump
    Assert 'Clearing node selection removes the node marker' ($browser.SelectedJointIndex -eq -1 -and (Field $browser 'raster').MarkerLines.Count -eq 0)
    $clipSelected=$browser.SelectClip('test-clip')
    Assert 'Clip selection enables transport, scrub and bind-pose controls' ($clipSelected -and $clipCombo.SelectedIndex -eq 1 -and $playButton.Enabled -and (-not $stopButton.Enabled) -and $resetButton.Enabled -and $scrub.Enabled -and $scrub.Maximum -eq 2 -and $scrub.Value -eq 0 -and $browser.AnimationFrame -eq 0)
    Assert 'Speed choices are labelled 1x, 2x, 4x and 8x with 1x selected at the new Normal' ($normalSpeed.Text -eq '1x' -and $fasterSpeed.Text -eq '2x' -and $fastestSpeed.Text -eq '4x' -and $quickestSpeed.Text -eq '8x' -and $normalSpeed.Selected -and (-not $fasterSpeed.Selected) -and (-not $fastestSpeed.Selected) -and (-not $quickestSpeed.Selected) -and (-not $speedReadout.Visible))
    Assert 'Clip picker and details show the 0.2 s clip as 0.8 s at the new 1x speed' ($clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 0.8 s at 1x)' -and $animDetails.Text.Contains('0.2 s source (0.8 s at 1x)') -and $animDetails.Text.Contains('Normal = quarter source speed') -and $animDetails.Text.Contains('inspect-v3'))
    $fasterSpeed.PerformClick(); Pump
    Assert 'Pressing 2x selects 2x and shows the 0.4 s playback duration' ([Math]::Abs($browser.AnimationMultiplier-2.0) -lt 1e-9 -and $fasterSpeed.Selected -and (-not $normalSpeed.Selected) -and $clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 0.4 s at 2x)' -and $animDetails.Text.Contains('0.4 s at 2x'))
    $normalSpeed.PerformClick(); Pump
    $normalSpeed.PerformClick(); Pump
    Assert 'Pressing 1x again steps down to 0.5x and shows the 1.6 s playback duration with the readout' ([Math]::Abs($browser.AnimationMultiplier-0.5) -lt 1e-9 -and (-not $normalSpeed.Selected) -and $speedReadout.Visible -and $speedReadout.Text -eq '0.5x' -and $clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 1.6 s at 0.5x)')
    $normalSpeed.PerformClick(); Pump
    Assert 'Pressing 1x restores the new Normal 1x and hides the readout' ([Math]::Abs($browser.AnimationMultiplier-1.0) -lt 1e-9 -and $normalSpeed.Selected -and (-not $speedReadout.Visible) -and $clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 0.8 s at 1x)')
    $browser.PlayAnimation('test-clip'); Pump
    Assert 'Play starts playback and shows Pause' ($browser.IsAnimating -and $playButton.Text -eq 'Pause' -and $stopButton.Enabled)
    $browser.PauseAnimation(); Pump
    Assert 'Pause stops playback and restores the Play label' ((-not $browser.IsAnimating) -and $playButton.Text -eq 'Play')
    $scrub.Value=1; Pump
    Assert 'Moving the scrub bar seeks to that source frame and pauses' ($browser.AnimationFrame -eq 1 -and [Math]::Abs($browser.AnimationTime-0.1) -lt 1e-9 -and (-not $browser.IsAnimating))
    $fastestSpeed.PerformClick(); Pump
    Assert 'Frame steps stay source frames at 4x and show the 0.2 s playback duration' ($browser.AnimationFrame -eq 1 -and [Math]::Abs($browser.AnimationTime-0.1) -lt 1e-9 -and $fastestSpeed.Selected -and $clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 0.2 s at 4x)')
    $quickestSpeed.PerformClick(); Pump
    Assert 'Pressing 8x shows the 0.1 s playback duration' ([Math]::Abs($browser.AnimationMultiplier-8.0) -lt 1e-9 -and $quickestSpeed.Selected -and $clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 0.1 s at 8x)')
    $normalSpeed.PerformClick(); Pump
    Assert 'Returning to 1x keeps the shown source frame and restores the 0.8 s duration' ([Math]::Abs($browser.AnimationMultiplier-1.0) -lt 1e-9 -and $normalSpeed.Selected -and $browser.AnimationFrame -eq 1 -and [Math]::Abs($browser.AnimationTime-0.1) -lt 1e-9 -and $clipCombo.Items[1] -eq 'test-clip (3 frames, 0.2 s source, 0.8 s at 1x)')
    $scrub.Value=2; Pump
    $browser.StopAnimation(); Pump
    Assert 'Stop returns to the first frame while keeping the clip selected' ($browser.AnimationFrame -eq 0 -and $browser.IsAnimating -eq $false -and $clipCombo.SelectedIndex -eq 1 -and $scrub.Value -eq 0)
    $scrub.Value=2; Pump
    $resetButton.PerformClick(); Pump
    Assert 'Reset to bind pose clears the clip and returns to frame zero' ($clipCombo.SelectedIndex -eq 0 -and $browser.AnimationFrame -eq 0 -and (-not $browser.IsAnimating) -and (-not $playButton.Enabled) -and (-not $resetButton.Enabled) -and $noClips.Visible -eq $false)
    # Single-frame clips and unavailable staged clips (audit defect 2).
    $singleClip=[DqixModelClip]::new();$singleClip.Name='stand';$singleClip.Duration=0
    $singleTrack=[DqixModelJointTrack]::new();$singleTrack.Joint=0;$singleTrack.Times=[double[]]@(0);$singleTrack.Frames=[Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity)
    $singleClip.Tracks.Add($singleTrack);$animMesh.Clips.Add($singleClip)
    InvokePrivate $browser 'PrepareAnimation' @()|Out-Null; Pump
    $singleSelected=$browser.SelectClip('stand')
    Assert 'Single-frame clip is listed and selectable' ($singleSelected -and $clipCombo.Items.Count -eq 3 -and $clipCombo.SelectedIndex -eq 2 -and $playButton.Enabled -and $browser.AnimationFrame -eq 0)
    $browser.PlayAnimation('stand'); Pump
    Assert 'Single-frame clip Play is accepted and holds frame zero' ((-not $browser.IsAnimating) -and $browser.StatusText.Contains("Showing 'stand'") -and $browser.AnimationFrame -eq 0)
    $browser.PauseAnimation(); Pump
    Assert 'Single-frame clip pauses cleanly' ((-not $browser.IsAnimating) -and $playButton.Text -eq 'Play')
    $animResult.UnavailableAnimations=1
    [void]$browser.SelectClip('stand'); Pump
    Assert 'Unavailable staged clips are reported without guessing a clip row' ($browser.StatusText.Contains('1 staged clip(s) unavailable') -and $browser.Clips.Count -eq 2 -and $browser.StatusText -notmatch 'guessed')
    $animResult.UnavailableAnimations=0
    $noPlayableMesh=[DqixModelMesh]::new();$noPlayableMesh.ModelName='no-playable'
    $noPlayableResult=[DqixModelResult]::new();$noPlayableResult.Mesh=$noPlayableMesh;$noPlayableResult.ContextId='synthetic:no-playable';$noPlayableResult.CacheKey='synthetic:no-playable';$noPlayableResult.UnavailableAnimations=1
    $browser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($browser,$noPlayableResult)
    InvokePrivate $browser 'Present' @($noPlayableResult)|Out-Null
    InvokePrivate $browser 'PrepareAnimation' @()|Out-Null; Pump
    Assert 'Model with no emitted clips says staged clips are unavailable' ($noClips.Visible -and $noClips.Text.Contains('1 staged clip(s) unavailable'))

    # Empty geometry must show a clear status instead of a silent blank or stale frame.
    $emptyMesh=[DqixModelMesh]::new();$emptyMesh.ModelName='empty-model';$emptyMesh.Bounds=[Windows.Media.Media3D.Rect3D]::Empty
    $emptyResult=[DqixModelResult]::new();$emptyResult.Mesh=$emptyMesh;$emptyResult.ContextId='synthetic:empty';$emptyResult.CacheKey='synthetic:empty'
    $browser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($browser,$emptyResult)
    InvokePrivate $browser 'Present' @($emptyResult)|Out-Null
    InvokePrivate $browser 'PrepareAnimation' @()|Out-Null; Pump
    $stateControl=$browser.Controls.Find('ModelState',$true)[0]
    Assert 'Empty model shows drawable-geometry status rather than a silent blank frame' ($stateControl.Visible -and $stateControl.Text.Contains('No drawable geometry') -and $surface.Image -ne $null)
    $browser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($browser,$result)
    InvokePrivate $browser 'Present' @($result)|Out-Null
    InvokePrivate $browser 'PrepareAnimation' @()|Out-Null; Pump
    Assert 'Successful present hides the status overlay again' (-not $stateControl.Visible)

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

