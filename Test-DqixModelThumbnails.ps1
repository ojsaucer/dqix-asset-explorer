# Tests the M2 common-browsing and model-thumbnail contracts
# (DQIX-UI-CONSISTENCY-ROM-ONLY-PLAN sections 2-3): versioned ROM-scoped thumbnail keys,
# separate failure sentinels with fingerprint retry, bounded/cancellable thumbnail work,
# Models list/grid parity with preserved state, shared appearance, and item states.
# Runs in a fresh STA Windows PowerShell process. No ROM or checkpoint is required:
# fixture contexts stand in for indexed model files and no real conversion ever runs.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh powershell.exe -STA process.'}
# The app sets compatible text rendering off once at startup (Program.cs) and is DPI aware from its
# manifest. These layout checks measure the 100% logical layout at 96 DPI whatever the host scaling
# is. Pin the process unaware (96 DPI) before any control exists, then apply the app's text mode;
# otherwise WPF type loading switches GDI+ text metrics to the host DPI mid-run and the caption line
# grows far past its logical height, shrinking the thumbnail image area the app lays out.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class DqixThumbsDpi { [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr v); }'
try { [DqixThumbsDpi]::SetProcessDpiAwarenessContext([IntPtr](-1))|Out-Null } catch {}
[Windows.Forms.Application]::SetCompatibleTextRenderingDefault($false)
. "$PSScriptRoot\scripts\DqixTestOutput.ps1"
$run=New-DqixTestRun 'mt'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
[IO.Directory]::CreateDirectory($run)|Out-Null
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$helpers += @('DqixAllFilesBrowser.cs','DqixWork.cs')
function Resolve-DqixHelper([string]$Name){
    $flat=Join-Path $PSScriptRoot $Name
    if(Test-Path -LiteralPath $flat -PathType Leaf){return $flat}
    $desktop=Join-Path $PSScriptRoot 'src\DqixDesktop'
    $hit=@(Get-ChildItem -LiteralPath $desktop -Recurse -File -Filter $Name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\/](bin|obj)[\/]' } | Sort-Object FullName | Select-Object -First 1)
    if($hit.Count -gt 0){return $hit[0].FullName}
    return $flat
}
$hashes=@{}
$helperSha=[Security.Cryptography.SHA256]::Create()
try{foreach($name in $helpers){$hashes[$name]=[BitConverter]::ToString($helperSha.ComputeHash([IO.File]::ReadAllBytes(((Resolve-DqixHelper $name))))).Replace('-','')}}finally{$helperSha.Dispose()}
if (!('DqixModelThumbnailRecipe' -as [type])) { & "$PSScriptRoot\CompileAll2.ps1" 6>$null }
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Name=$Name;Passed=$true})
}
function Pump([scriptblock]$Ready,[string]$Label){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(&$Ready){return}
        if($clock.Elapsed.TotalSeconds -gt 30){throw "Timed out: $Label"}
        Start-Sleep -Milliseconds 10
    }while($true)
}
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
try{
    # --- Versioned recipe keys (section 3) ---
    $sha=('a'*64)
    $keyA=[DqixModelThumbnailRecipe]::Key('ctx',$sha,$sha,'inv',[DqixModelResources]::ConverterSHA256,[DqixModelGeometry]::Version,[DqixModelBrowser]::ThumbnailRasterVersion,44,44)
    $keyB=[DqixModelThumbnailRecipe]::Key('ctx',$sha,$sha,'inv',[DqixModelResources]::ConverterSHA256,[DqixModelGeometry]::Version,[DqixModelBrowser]::ThumbnailRasterVersion,44,44)
    $keyC=[DqixModelThumbnailRecipe]::Key('ctx',$sha,$sha,'inv-changed',[DqixModelResources]::ConverterSHA256,[DqixModelGeometry]::Version,[DqixModelBrowser]::ThumbnailRasterVersion,44,44)
    Assert 'Thumbnail keys are deterministic 64-hex' ($keyA -eq $keyB -and $keyA.Length -eq 64 -and $keyA -match '^[0-9a-f]{64}$')
    Assert 'Thumbnail keys change with dependency fingerprints' ($keyA -ne $keyC)
    Assert 'Grid and list sizes stay separate rows/tiles (44 vs tile area)' ([DqixModelThumbnailRecipe]::ListWidth -eq 44 -and [DqixThumbnailList]::RowHeight -eq 52)
    $print=[DqixModelThumbnailRecipe]::Fingerprint('ctx',$sha,$sha,'inv',[DqixModelResources]::ConverterSHA256,[DqixModelGeometry]::Version,[DqixModelBrowser]::ThumbnailRasterVersion,44,44)
    Assert 'Fingerprint carries recipe versions and dimensions' ($print.Contains('dqix-model-thumb-1') -and $print.Contains('44x44'))
    Assert 'Thumbnail raster version is bumped for 0/50/80 thumbnails, stand clip and material frames' ([DqixModelBrowser]::ThumbnailRasterVersion -eq 'dqix-model-raster-11' -and $print.Contains('dqix-model-raster-11'))
    Assert 'Thumbnail fingerprint names the canonical and the turned fallback yaw' ($print.EndsWith('0.5/0.15/0') -and [DqixModelThumbnailRecipe]::CanonicalYaw -eq 0.5 -and [DqixModelThumbnailRecipe]::TurnedYaw -eq 0.0)
    # --- Thumbnail-path speed guards: file-hash memo and UV-only atlas pass ---
    $token=[Threading.CancellationToken]::None
    $memoFile=Join-Path $run 'hash-memo.bin'
    [IO.File]::WriteAllText($memoFile,'same-length-A')
    $memo1=[DqixModelResources]::Hash($memoFile,$token)
    $memo2=[DqixModelResources]::Hash($memoFile,$token)
    Assert 'Repeated unchanged file hash uses the exact memoized hash' ($memo1 -eq $memo2 -and $memo1 -ceq (Get-FileHash -LiteralPath $memoFile -Algorithm SHA256).Hash.ToLowerInvariant())
    [IO.File]::WriteAllText($memoFile,'same-length-B')
    $memo3=[DqixModelResources]::Hash($memoFile,$token)
    Assert 'Hash memo invalidates when same-length file content changes' ($memo3 -ne $memo1 -and $memo3 -ceq (Get-FileHash -LiteralPath $memoFile -Algorithm SHA256).Hash.ToLowerInvariant())
    $atlasSource=New-Object Drawing.Bitmap(4,4,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $atlas=New-Object Drawing.Bitmap(4,4)
    try{
        for($y=0;$y -lt 4;$y++){for($x=0;$x -lt 4;$x++){$atlasSource.SetPixel($x,$y,[Drawing.Color]::FromArgb(255,($x*40),($y*60),($x+$y)*20))}}
        $mode=[DqixModelResources+Addressing]::new()
        $parts=@()
        for($n=0;$n -lt 2;$n++){
            $part=[DqixModelPart]::new()
            foreach($uv in @(@(0.25,0.25),@(1.5,0.75),@(0.75,1.25))){
                $part.Positions.Add((New-Object Windows.Media.Media3D.Point3D(0,0,0)))
                $part.UV.Add((New-Object Windows.Point($uv[0],$uv[1])))
            }
            $part.Indices.Add(0);$part.Indices.Add(1);$part.Indices.Add(2)
            $parts+=$part
        }
        $atlas=[DqixModelResources]::SamplingAtlas($parts[0],$atlasSource,$mode,$token)
        $noMat=@([DqixModelResources].GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic')|Where-Object {$_.Name -eq 'SamplingAtlas' -and $_.GetParameters().Count -eq 7})[0]
        $atlasArgs=[object[]]@($parts[1].PSObject.BaseObject,$atlasSource.PSObject.BaseObject,$mode.PSObject.BaseObject,$token,$false,0,0)
        $atlasNone=$noMat.Invoke($null,$atlasArgs)
        $sameUv=$true
        for($i=0;$i -lt $parts[0].UV.Count;$i++){
            if([Math]::Abs($parts[0].UV[$i].X-$parts[1].UV[$i].X) -gt 1e-12 -or [Math]::Abs($parts[0].UV[$i].Y-$parts[1].UV[$i].Y) -gt 1e-12){$sameUv=$false}
        }
        Assert 'Cache-hit atlas skips pixels but rewrites identical UVs and dimensions' ($atlasNone -eq $null -and $atlas -ne $null -and $atlasArgs[5] -eq $atlas.Width -and $atlasArgs[6] -eq $atlas.Height -and $atlas.Width -gt 4 -and $sameUv)
    }finally{$atlasSource.Dispose();if($atlas){$atlas.Dispose()}}

    # --- Native texture addressing fallback when the bounded atlas refuses (audit defect 1) ---
    $nativeSource=New-Object Drawing.Bitmap(4,4,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $nativeFile=Join-Path $run 'native-fallback.png'
    try{
        for($y=0;$y -lt 4;$y++){for($x=0;$x -lt 4;$x++){$nativeSource.SetPixel($x,$y,[Drawing.Color]::FromArgb(255,200,40,60))}}
        $nativeSource.Save($nativeFile,[Drawing.Imaging.ImageFormat]::Png)
        $widePart=[DqixModelPart]::new();$widePart.MaterialIndex=0;$widePart.MaterialName='wide-native'
        foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$widePart.Positions.Add($p)}
        foreach($uv in @(@(0.1,0.1),@(33.1,0.1),@(0.1,1.1))){$widePart.UV.Add((New-Object Windows.Point($uv[0],$uv[1])))}
        $widePart.Indices.Add(0);$widePart.Indices.Add(1);$widePart.Indices.Add(2)
        $mode=[DqixModelResources+Addressing]::new()
        $mode.Parameters=[uint32](([uint32]1 -shl 16) -bor ([uint32]1 -shl 17) -bor ([uint32]1 -shl 18) -bor ([uint32]1 -shl 19))
        $atlasRefused=$false
        try{[void][DqixModelResources]::SamplingAtlas($widePart,$nativeSource,$mode,$token)}catch [IO.InvalidDataException]{$atlasRefused=$true}
        $sampleMethod=@([DqixModelResources].GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic')|Where-Object{$_.Name -eq 'PreviewTextureSampling'})[0]
        $sampleArgs=[object[]]@($widePart.PSObject.BaseObject,$nativeSource.PSObject.BaseObject,$mode.PSObject.BaseObject,$token,$false,0,0,$false)
        $sampleResult=$sampleMethod.Invoke($null,$sampleArgs)
        Assert 'Atlas domain limit falls back to native texture addressing and transformed UVs' ($atlasRefused -and $sampleResult -eq $null -and $sampleArgs[7] -eq $true -and $sampleArgs[5] -eq 4 -and $sampleArgs[6] -eq 4 -and [Math]::Abs($widePart.UV[1].X-33.1) -lt 1e-9 -and $widePart.TextureRepeatS -and $widePart.TextureRepeatT -and $widePart.TextureMirrorS -and $widePart.TextureMirrorT)
        # A 512px texture with a 2-tile span passes the 32-tile check but exceeds the 1024px atlas cap.
        $wideImage=New-Object Drawing.Bitmap(512,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try{
            $wideImage.SetPixel(0,0,[Drawing.Color]::FromArgb(255,200,40,60))
            $dimPart=[DqixModelPart]::new();$dimPart.MaterialIndex=1
            foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$dimPart.Positions.Add($p)}
            foreach($uv in @(@(0.1,0.1),@(2.1,0.1),@(0.1,1.1))){$dimPart.UV.Add((New-Object Windows.Point($uv[0],$uv[1])))}
            $dimPart.Indices.Add(0);$dimPart.Indices.Add(1);$dimPart.Indices.Add(2)
            $dimMode=[DqixModelResources+Addressing]::new();$dimMode.Parameters=[uint32]([uint32]1 -shl 16)
            $dimArgs=[object[]]@($dimPart.PSObject.BaseObject,$wideImage.PSObject.BaseObject,$dimMode.PSObject.BaseObject,$token,$false,0,0,$false)
            $dimResult=$sampleMethod.Invoke($null,$dimArgs)
            Assert 'Atlas dimension limit falls back to native texture addressing' ($dimResult -eq $null -and $dimArgs[7] -eq $true -and [Math]::Abs($dimPart.UV[1].X-2.1) -lt 1e-9 -and $dimPart.TextureRepeatS -and (-not $dimPart.TextureMirrorS))
            $badMode=[DqixModelResources+Addressing]::new();$badMode.UnsupportedReason='fixture unsupported transform'
            $badThrew=$false
            try{$badArgs=[object[]]@($dimPart.PSObject.BaseObject,$wideImage.PSObject.BaseObject,$badMode.PSObject.BaseObject,$token,$false,0,0,$false);[void]$sampleMethod.Invoke($null,$badArgs)}catch{$badThrew=$_.Exception.ToString().Contains('Unsupported native material transform.')}
            Assert 'Unsupported native transforms still refuse instead of using the fallback' $badThrew
        }finally{$wideImage.Dispose()}
        # The rasterizer samples the native texture through the existing wrap/mirror/clamp flags.
        $widePart.TexturePath=$nativeFile
        $nativeTexture=[DqixModelTexture]::FromFile($nativeFile)
        $nativeTexture.ApplyAddressing($widePart)
        $rasterCamera=[DqixModelCamera]::new();$rasterCamera.Center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$rasterCamera.Radius=[Math]::Sqrt(5)/2;$rasterCamera.Reset(1.0)
        $rasterFrame=[DqixModelFrame]::new(64,64,28,32,42)
        $wideMesh=[DqixModelMesh]::new();$wideMesh.Parts.Add($widePart)
        $textureLookup=[Func[DqixModelPart,DqixModelTexture]]{param($part) return $nativeTexture}
        [void][DqixModelRasterizer]::Render($rasterFrame,$rasterCamera,$wideMesh.Parts,$textureLookup,[DqixModelRasterOptions]::new(),$token)
        $nativePixels=0;$pinkPixels=0
        for($i=0;$i -lt $rasterFrame.Pixels.Length;$i+=4){$bp=[int]$rasterFrame.Pixels[$i];$gp=[int]$rasterFrame.Pixels[$i+1];$rp=[int]$rasterFrame.Pixels[$i+2];if($rp -ne 28 -or $gp -ne 32 -or $bp -ne 42){$nativePixels++};if($rp -eq 230 -and $gp -eq 65 -and $bp -eq 175){$pinkPixels++}}
        Assert 'Native-addressed fallback renders real texture pixels, never pink fallback' ($nativePixels -gt 100 -and $pinkPixels -eq 0)
    }finally{$nativeSource.Dispose()}
    # --- ROM-scoped disk cache with separate failure sentinels ---
    $cache=[DqixModelThumbnailCache]::new((Join-Path $run 'model-cache'))
    Assert 'Cache rejects non-hex keys' ($cache.DiskPath('zzz') -eq $null -and $cache.DiskPath('') -eq $null)
    $bmp=New-Object Drawing.Bitmap(8,6)
    try{
        $g=[Drawing.Graphics]::FromImage($bmp);$g.Clear([Drawing.Color]::FromArgb(10,20,30));$g.Dispose()
        $cache.WriteDisk($keyA,$bmp)
        $back=$cache.ReadDisk($keyA)
        Assert 'Disk roundtrip preserves pixels' ($back -ne $null -and $back.Width -eq 8 -and $back.Height -eq 6 -and $back.GetPixel(0,0).ToArgb() -eq $bmp.GetPixel(0,0).ToArgb())
        $back.Dispose()
        Assert 'Disk usage is accounted' ($cache.DiskBytes() -gt 0)
        $cache.PutMemory($keyA,$bmp)
        Assert 'Memory hit returns an entry' ($cache.GetMemory($keyA) -ne $null)
        $cache.ClearMemory()
        Assert 'Memory clear drops entries without touching disk' ($cache.GetMemory($keyA) -eq $null -and $cache.ReadDisk($keyA) -ne $null)
    }finally{$bmp.Dispose()}
    $junk=$cache.DiskPath($keyC)
    [IO.File]::WriteAllText($junk,'not a png')
    Assert 'Corrupt entries rebuild as a miss and are deleted' ($cache.ReadDisk($keyC) -eq $null -and ![IO.File]::Exists($junk))
    $big=$cache.DiskPath($keyC)
    [IO.File]::WriteAllBytes($big,(New-Object byte[] 2000000))
    Assert 'Oversize entries rebuild as a miss and are deleted' ($cache.ReadDisk($keyC) -eq $null -and ![IO.File]::Exists($big))
    Assert 'No failure recorded before any attempt' (!$cache.IsFailed($keyA,$print))
    $cache.MarkFailed($keyA,$print)
    Assert 'Same fingerprint stays failed without a retry storm' ($cache.IsFailed($keyA,$print))
    Assert 'Changed fingerprint retries' (!$cache.IsFailed($keyA,$print+'x'))
    $cache.ClearFailure($keyA)
    Assert 'Success clears the failure sentinel' (!$cache.IsFailed($keyA,$print))
    $oldPrint=[DqixModelThumbnailRecipe]::Fingerprint('ctx',$sha,$sha,'inv',[DqixModelResources]::ConverterSHA256,[DqixModelGeometry]::Version,'dqix-model-raster-10',44,44)
    $oldKey=[DqixModelThumbnailRecipe]::Key('ctx',$sha,$sha,'inv',[DqixModelResources]::ConverterSHA256,[DqixModelGeometry]::Version,'dqix-model-raster-10',44,44)
    $cache.MarkFailed($oldKey,$oldPrint)
    Assert 'An old raster-10 failure marker does not block the raster-11 key or fingerprint' ($oldKey -ne $keyA -and !$cache.IsFailed($keyA,$print) -and $cache.IsFailed($oldKey,$oldPrint))
    $cache.MarkFailed($null,$null)
    Assert 'Failure cache tolerates empty keys' ($true)

    # --- Bounded, cancellable thumbnail work (section 3) ---
    # Factories must be CLR delegates: PowerShell scriptblocks have no runspace on pool
    # threads, while production callers pass compiled C# delegates.
    Add-Type -TypeDefinition @'
public static class PrewarmProbe {
    public static readonly object Gate = new object();
    public static readonly System.Collections.Generic.List<string> Order = new System.Collections.Generic.List<string>();
    public static readonly System.Collections.Generic.List<string> StartOrder = new System.Collections.Generic.List<string>();
    public static int DelayMs;
    public static System.Threading.ThreadPriority PrioritySeen;
    public static System.Func<string, int, int, System.Threading.CancellationToken, System.Drawing.Bitmap> Renderer() { return Render; }
    static System.Drawing.Bitmap Render(string id, int width, int height, System.Threading.CancellationToken token) {
        PrioritySeen = System.Threading.Thread.CurrentThread.Priority;
        lock (Gate) { StartOrder.Add(id); }
        if (DelayMs > 0) { var clock = System.Diagnostics.Stopwatch.StartNew(); while (clock.ElapsedMilliseconds < DelayMs) { token.ThrowIfCancellationRequested(); System.Threading.Thread.SpinWait(500); } }
        token.ThrowIfCancellationRequested();
        lock (Gate) { Order.Add(id); }
        return new System.Drawing.Bitmap(8, 8);
    }
    public static string[] Snapshot() { lock (Gate) { return Order.ToArray(); } }
    public static string[] SnapshotStart() { lock (Gate) { return StartOrder.ToArray(); } }
    public static void Reset() { lock (Gate) { Order.Clear(); StartOrder.Clear(); } DelayMs = 0; }
}
public static class ThumbProbe {
    public static int Calls;
    public static System.Threading.ManualResetEvent Gate = new System.Threading.ManualResetEvent(false);
    public static System.Drawing.Bitmap MakeCounted() { System.Threading.Interlocked.Increment(ref Calls); return new System.Drawing.Bitmap(4, 4); }
    public static System.Drawing.Bitmap MakeNull() { return null; }
    public static System.Drawing.Bitmap MakeCancelled() { throw new System.OperationCanceledException(); }
    public static System.Drawing.Bitmap MakeBlocked() { Gate.WaitOne(); return new System.Drawing.Bitmap(2, 2); }
    public static System.Drawing.Bitmap MakeTiny() { return new System.Drawing.Bitmap(2, 2); }
    public static System.Func<System.Drawing.Bitmap> CountedFactory() { return new System.Func<System.Drawing.Bitmap>(MakeCounted); }
    public static System.Func<System.Drawing.Bitmap> NullFactory() { return new System.Func<System.Drawing.Bitmap>(MakeNull); }
    public static System.Func<System.Drawing.Bitmap> CancelledFactory() { return new System.Func<System.Drawing.Bitmap>(MakeCancelled); }
    public static System.Func<System.Drawing.Bitmap> BlockedFactory() { return new System.Func<System.Drawing.Bitmap>(MakeBlocked); }
    public static System.Func<System.Drawing.Bitmap> TinyFactory() { return new System.Func<System.Drawing.Bitmap>(MakeTiny); }
}
'@ -ReferencedAssemblies @('System.Drawing')
    $owner=New-Object Windows.Forms.Form
    $null=$owner.Handle
    try{
        $store=New-Object DqixThumbnailStore($owner,44,44)
        try{
            [ThumbProbe]::Calls=0
            $counted=[ThumbProbe]::CountedFactory()
            $store.Request('once',$counted)
            $store.Request('once',$counted)
            Pump {($store.Get('once') -ne $null) -or $store.IsFailed('once')} 'deduplicated thumbnail'
            Assert 'Duplicate requests convert once' ([ThumbProbe]::Calls -eq 1)
            $store.Request('missing',[ThumbProbe]::NullFactory())
            Pump {$store.IsFailed('missing')} 'failed thumbnail'
            Assert 'Null results are remembered failures, never blank retries' ($store.IsFailed('missing') -and $store.Get('missing') -eq $null)
            $store.Request('cancelled-page',[ThumbProbe]::CancelledFactory())
            Pump {!$store.IsPending('cancelled-page')} 'cancelled page thumbnail'
            Assert 'Cancelled page work is not remembered as unavailable' (!$store.IsFailed('cancelled-page') -and $store.Get('cancelled-page') -eq $null)
            $store.Request('cancelled-page',[ThumbProbe]::TinyFactory())
            Pump {$store.Get('cancelled-page') -ne $null} 'retry on returning to page'
            Assert 'Returning to a page can retry its cancelled thumbnail' ($store.Get('cancelled-page') -ne $null)
            [ThumbProbe]::Gate.Reset()|Out-Null
            $store.Request('block',[ThumbProbe]::BlockedFactory())
            $tiny=[ThumbProbe]::TinyFactory()
            for($i=0;$i -lt 200;$i++){
                $store.Request(('flood'+$i),$tiny)
            }
            Assert 'Queue stays bounded under flood' ($store.QueuedCount -le [DqixThumbnailStore]::MaxQueued)
            $store.ClearQueued()
            Assert 'Stale queued work is cancelled on new pages' ($store.QueuedCount -eq 0)
            [ThumbProbe]::Gate.Set()|Out-Null
            Pump {($store.Get('block') -ne $null) -or $store.IsFailed('block')} 'drained worker'
            Assert 'In-flight work still completes to its keyed entry' ($store.Get('block') -ne $null)
        }finally{$store.Dispose()}
    }finally{$owner.Dispose()}

    # Shared gallery keyboard scrolling: WinForms gets negative scroll offsets
    # but its setter takes positive content coordinates.
    $scrollForm=New-Object Windows.Forms.Form
    $gallery=[DqixTileGallery]::new()
    try{
        $scrollForm.ClientSize=[Drawing.Size]::new(270,300)
        $gallery.Dock=[Windows.Forms.DockStyle]::Fill
        $scrollForm.Controls.Add($gallery)
        for($i=0;$i -lt 30;$i++){$gallery.Items.Add([DqixTileItem]@{Title="scroll-$i"})}
        $scrollForm.Show();$gallery.Finish();[Windows.Forms.Application]::DoEvents()
        $keyDown=$gallery.GetType().GetMethod('OnKeyDown',$flags)
        $cellBounds=$gallery.GetType().GetMethod('CellBounds',$flags)
        $gallery.SetSelected($gallery.Items[0])
        for($i=0;$i -lt 8;$i++){
            $null=$keyDown.Invoke($gallery,[object[]]@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Down)))
            $bounds=$cellBounds.Invoke($gallery,[object[]]@($gallery.Items.IndexOf($gallery.SelectedItem)))
            $bounds.Offset($gallery.AutoScrollPosition)
            Assert "Down keeps selected tile $i fully in view" ($bounds.Top -ge 0 -and $bounds.Bottom -le $gallery.ClientSize.Height)
        }
        Assert 'Down scrolls the gallery beyond the first viewport' ($gallery.AutoScrollPosition.Y -lt 0)
        for($i=0;$i -lt 8;$i++){
            $null=$keyDown.Invoke($gallery,[object[]]@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Up)))
            $bounds=$cellBounds.Invoke($gallery,[object[]]@($gallery.Items.IndexOf($gallery.SelectedItem)))
            $bounds.Offset($gallery.AutoScrollPosition)
            Assert "Up keeps selected tile $i fully in view" ($bounds.Top -ge 0 -and $bounds.Bottom -le $gallery.ClientSize.Height)
        }
        Assert 'Up returns to the first tile and viewport' ($gallery.SelectedItem -eq $gallery.Items[0] -and $gallery.AutoScrollPosition.Y -eq 0)
    }finally{$scrollForm.Dispose()}

    # --- Models list/grid parity with preserved state (section 2 rules 3-7) ---
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$run,[string[]]@())
    $options=[DqixModelOptions]::new()
    $options.Workspace=$run;$options.CodeDirectory=$PSScriptRoot;$options.CacheDirectory=Join-Path $run 'model-cache'
    foreach($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){
        $options.HelperHashes.Add($name,$hashes[$name])
    }
    $browser=[DqixModelBrowser]::new($library,$options)
    try{
        $null=$browser.Handle
        $type=$browser.GetType()
        $browser.UseSelectedTextureOnly($false)
        $index=[DqixModelIndex]::new()
        foreach($id in @('a','b','c')){
            $context=[DqixModelContext]::new()
            $context.Id=$id;$context.Source="fixture-$id";$context.OriginalId="fixture-$id"
            $context.IndexError="Expected fixture rejection $id"
            $index.Contexts.Add($context)
        }
        $type.GetField('index',$flags).SetValue($browser,$index)
        $filter=$type.GetMethod('Filter',$flags)
        $null=$filter.Invoke($browser,[object[]]@($null))
        $choices=$type.GetField('choices',$flags).GetValue($browser)
        Assert 'List shows every indexed context' ($browser.VisibleContextCount -eq 3)
        Assert 'Row sizing reuses the shared 52px/44px constants' ($choices.ItemHeight -eq [DqixThumbnailList]::RowHeight)
        $before=$choices.SelectedItem.Id
        $browser.SetGridLayout($true)
        $grid=$type.GetField('modelGrid',$flags).GetValue($browser)
        Assert 'Grid toggle keeps the shared toggle contract visible' ($browser.GridLayout -and $grid.Visible -and !$choices.Visible)
        Assert 'Grid shows the same entries as the list' ($grid.Items.Count -eq 3)
        Assert 'Layout toggle preserves the selected source/context' ($type.GetField('pendingGridSelect',$flags).GetValue($browser) -eq $before)
        $browser.SetGridLayout($false)
        Assert 'Returning to the list preserves selection and entries' (!$browser.GridLayout -and $choices.Visible -and $choices.SelectedItem.Id -eq $before -and $browser.VisibleContextCount -eq 3)
        $browser.SetSharedQuery('fixture-b')
        Assert 'Shared search filters without starting hidden loads' ($browser.VisibleContextCount -eq 1 -and $choices.SelectedItem.Id -eq 'b')
        $browser.SetGridLayout($true)
        Assert 'Search query survives layout toggles' ($browser.VisibleContextCount -eq 1 -and $grid.Items.Count -eq 1)
        $browser.SetGridLayout($false)
        $browser.SetSharedQuery('')
        $shared=New-Object DqixPreviewAppearance
        $browser.PreviewAppearance=$shared
        Assert 'Theme/background choice is shared by reference' ([object]::ReferenceEquals($browser.PreviewAppearance,$shared) -and [object]::ReferenceEquals($grid.Appearance,$shared))
        $metrics=$browser.ThumbnailMetrics()
        Assert 'Cold/warm latency, heartbeat, memory and cache are reported' ($metrics.Contains('cold p50') -and $metrics.Contains('warm p50') -and $metrics.Contains('heartbeat') -and $metrics.Contains('disk'))
        $describe=$type.GetMethod('Describe',$flags)
        $probe=[DqixModelContext]::new()
        $probe.Id='probe';$probe.Source='probe.nsbmd';$probe.OriginalId='probe';$probe.IndexError='nope'
        $meta=$describe.Invoke($browser,[object[]]@($probe))
        Assert 'Rejected contexts are metadata-only with reasons' ($meta.State -eq [DqixBrowserItemState]::MetadataOnly -and $meta.Capabilities -eq [DqixBrowserCapability]::MetadataOnly)
        $probe.IndexError=$null;$probe.LastDisposition='Indexed; geometry not yet verified'
        $loading=$describe.Invoke($browser,[object[]]@($probe))
        Assert 'Unopened contexts stay Loading, never Ready' ($loading.State -eq [DqixBrowserItemState]::Loading)
        $probe.LastDisposition='Unavailable: missing bytes'
        $unavail=$describe.Invoke($browser,[object[]]@($probe))
        Assert 'Unavailable contexts carry actionable reasons' ($unavail.State -eq [DqixBrowserItemState]::Unavailable -and $unavail.UnavailableReason.Contains('missing'))
        $probe.LastDisposition='Verified textured static approximation'
        $ready=$describe.Invoke($browser,[object[]]@($probe))
        Assert 'Unopened verified geometry is preview-only, not ready' ($ready.State -eq [DqixBrowserItemState]::PreviewOnly)
        $probe.LastDisposition='Geometry with explicit untextured materials'
        $flat=$describe.Invoke($browser,[object[]]@($probe))
        Assert 'Untextured geometry is explicit, never a fallback image' ($flat.ExplicitlyUntextured -and $flat.Subtitle -eq 'explicitly untextured')
        $probe.LastDisposition='Verified native flat material colour (no texture) static approximation'
        $nativeFlat=$describe.Invoke($browser,[object[]]@($probe))
        Assert 'Native flat-colour geometry reads as explicitly untextured' ($nativeFlat.ExplicitlyUntextured -and $nativeFlat.Subtitle -eq 'explicitly untextured')
        # A broken source fails fast with a fingerprinted failure sentinel instead of retrying every paint.
        $broken=[DqixModelContext]::new()
        $broken.Id='broken';$broken.Source='broken.nsbmd';$broken.OriginalId='broken'
        $broken.SourceSHA256=('0'*64);$broken.NativeSHA256=('1'*64)
        $render=$type.GetMethod('RenderModelThumbnail',$flags)
        $gen=$type.GetField('filterVersion',$flags).GetValue($browser)
        $out=$render.Invoke($browser,[object[]]@($broken,44,44,$gen,[Threading.CancellationToken]::None))
        Assert 'Broken sources render nothing displayable' ($out -eq $null)
        $lease=$type.GetField('thumbnailLease',$flags).GetValue($browser)
        $sharedCache=$lease.Cache
        $brokenDisplay=[DqixThumbnailIdentity]::Master($broken,$null,$null).WithSize(44,44)
        [string]$brokenReason=''
        $brokenFailed=$sharedCache.IsUnavailable($brokenDisplay,[ref]$brokenReason)
        Assert 'Broken sources leave a retry-on-change sentinel' ($sharedCache -ne $null -and $brokenFailed -and $brokenReason.Length -gt 0)
        $brokenChanged=$brokenDisplay.Clone();$brokenChanged.SourceSha256=('2'*64)
        [string]$changedReason=''
        Assert 'Changed dependency fingerprint retries instead of reusing the failure' (-not $sharedCache.IsUnavailable($brokenChanged,[ref]$changedReason))
        $staleCancelled=$false
        try{$null=$render.Invoke($browser,[object[]]@($broken,44,44,($gen+9999),[Threading.CancellationToken]::None))}catch{
            $staleCancelled=$_.Exception.ToString().Contains('OperationCanceledException')
        }
        Assert 'Stale generations cancel instead of caching an unavailable thumbnail' $staleCancelled
        # Models use the same 100-entry page size as Textures/Sprites. Keep fixture
        # entries unavailable so pagination tests never invoke a real converter.
        $index.Contexts.Clear()
        for($i=0;$i -lt 205;$i++){
            $context=[DqixModelContext]::new()
            $context.Id="page-$i";$context.Source="fixture-page-$i";$context.OriginalId="fixture-page-$i"
            $context.IndexError='Pagination fixture'
            $index.Contexts.Add($context)
        }
        $null=$filter.Invoke($browser,[object[]]@($null))
        Assert 'Models start with 100 entries on page one' ($browser.PageIndex -eq 0 -and $browser.PageCount -eq 3 -and $browser.VisibleContextCount -eq 100 -and $browser.MatchingContextCount -eq 205)
        Assert 'Cannot page before the first model' (!$browser.ChangePage(-1))
        Assert 'Next page contains the next 100 models' ($browser.ChangePage(1) -and $browser.PageIndex -eq 1 -and $choices.Items[0].Id -eq 'page-100' -and $browser.VisibleContextCount -eq 100)
        $browser.SetGridLayout($true)
        Assert 'Grid toggle retains the current page and selection' ($browser.PageIndex -eq 1 -and $grid.Items.Count -eq 100 -and $choices.SelectedItem.Id -eq 'page-100')
        Assert 'Final page contains only remaining models' ($browser.ChangePage(1) -and $browser.PageIndex -eq 2 -and $grid.Items.Count -eq 5 -and $choices.Items[0].Id -eq 'page-200')
        Assert 'Cannot page past the last model' (!$browser.ChangePage(1))
        $browser.SetGridLayout($false)
        Assert 'Returning to list keeps the final page' ($browser.PageIndex -eq 2 -and $browser.VisibleContextCount -eq 5)
        $browser.SetSharedQuery('fixture-page-204')
        Assert 'Search covers all pages and resets pagination' ($browser.PageIndex -eq 0 -and $browser.PageCount -eq 1 -and $browser.VisibleContextCount -eq 1 -and $choices.SelectedItem.Id -eq 'page-204')
        $browser.SetSharedQuery('missing-model')
        Assert 'Empty results have one empty page and no navigation' ($browser.PageCount -eq 1 -and $browser.VisibleContextCount -eq 0 -and !$browser.ChangePage(1) -and !$browser.ChangePage(-1))
        $browser.SetSharedQuery('')
        $browser.SelectContext('page-204')
        Assert 'Direct context navigation opens its containing page' ($browser.PageIndex -eq 2 -and $choices.SelectedItem.Id -eq 'page-204')
        Assert 'Previous page works after direct context navigation' ($browser.ChangePage(-1) -and $browser.PageIndex -eq 1)

        # --- Catalog-derived Filter by groups (records, event family, source rules) ---
        $recordsField=[DqixModelContext].GetField('Records',[Reflection.BindingFlags]'Instance,NonPublic,Public')
        $catCtx=[DqixModelContext]::new();$catCtx.Id='cat';$catCtx.Source='data/unknown/cat.bin'
        $catRow=[Dqix.Data.DqixRow]::new();$catRow.Add('Category','UI')
        $recordsField.GetValue($catCtx).Add([DqixCatalogRow]::new($catRow))
        Assert 'Filter group uses catalog Category before path guesses' ([DqixModelCatalogGroups]::GroupOf($catCtx) -eq 'UI')
        $evtCtx=[DqixModelContext]::new();$evtCtx.Id='evt';$evtCtx.Source='data/unknown/evt.bin'
        $evtRow=[Dqix.Data.DqixRow]::new();$evtRow.Add('Category','Characters');$evtRow.Add('SourceContextSubcategory','Battle-archive CHR model resources')
        $recordsField.GetValue($evtCtx).Add([DqixCatalogRow]::new($evtRow))
        Assert 'Filter group maps catalog event CHR families to Event' ([DqixModelCatalogGroups]::GroupOf($evtCtx) -eq 'Event')
        $srcCtx=[DqixModelContext]::new();$srcCtx.Id='src';$srcCtx.Source='data/status/menu.bin'
        Assert 'Models without catalog rows use existing catalog source rules' ([DqixModelCatalogGroups]::GroupOf($srcCtx) -eq 'UI')
        Assert 'Models with no admitted category are Unclassified, never guessed' (([DqixModelContext]::new()).Source -eq $null -and [DqixModelCatalogGroups]::GroupOf([DqixModelContext]::new()) -eq 'Unclassified')

        $index.Contexts.Clear()
        for($i=0;$i -lt 130;$i++){
            $context=[DqixModelContext]::new()
            $context.Id=('pw-{0:d3}' -f $i);$context.OriginalId=$context.Id
            if($i -lt 100){$context.Source="data/effect/page-$i.nsbmd"}elseif($i -lt 115){$context.Source="data/enemy/page-$i.nsbmd"}else{$context.Source="data/chara/page-$i.nsbmd"}
            $index.Contexts.Add($context)
        }
        $bad=[DqixModelContext]::new();$bad.Id='pw-bad';$bad.OriginalId='pw-bad';$bad.Source='data/effect/bad.nsbmd';$bad.IndexError='fixture rejection'
        $index.Contexts.Insert(5,$bad)
        $type.GetField('active',$flags).SetValue($browser,$false)
        $browser.UseSelectedTextureOnly($false)
        $null=$filter.Invoke($browser,[object[]]@($null))
        Assert 'All group shows the whole current page' ($browser.GroupFilter -eq 'All' -and $browser.MatchingContextCount -eq 131 -and $browser.VisibleContextCount -eq 100)
        $browser.GroupFilter='Characters'
        Assert 'Filter by Characters uses catalog source categories' ($browser.GroupFilter -eq 'Characters' -and $browser.MatchingContextCount -eq 15 -and $browser.VisibleContextCount -eq 15)
        $browser.GroupFilter='Monsters'
        Assert 'Filter by Monsters uses catalog source categories' ($browser.GroupFilter -eq 'Monsters' -and $browser.MatchingContextCount -eq 15)
        $browser.GroupFilter='Unclassified'
        Assert 'Filter by Unclassified shows models with no matched category' ($browser.GroupFilter -eq 'Unclassified' -and $browser.MatchingContextCount -eq 0)
        $browser.GroupFilter='All'

        # --- Model browser filter bar and thumbnail size (Jay 2026-12-24) ---
        $allButton=@($browser.Controls.Find('AllModels',$true))
        Assert 'All models button is removed from the Models browser' ($allButton.Count -eq 0)
        $sizeBox=$browser.Controls.Find('ModelThumbnailSize',$true)[0]
        $filterBar=$browser.Controls.Find('ModelBrowserFilters',$true)[0]
        $combo=$browser.Controls.Find('ModelGroupFilter',$true)[0]
        $filterRow=$browser.Controls.Find('ModelFilters',$true)[0]
        $listPane=$choices.Parent.Parent
        Assert 'Thumbnail size control offers Small to Extra large with Small as default' ($sizeBox -ne $null -and $sizeBox.Items.Count -eq [DqixModelThumbnailSizes]::Names.Length -and [string]$sizeBox.Items[0] -eq 'Small' -and [string]$sizeBox.Items[$sizeBox.Items.Count-1] -eq 'Extra large' -and $sizeBox.SelectedIndex -eq 0 -and $browser.ThumbnailSizeIndex -eq 0)
        Assert 'Filter by and thumbnail size live in the browser pane top bar, not the lower filter row' ($filterBar -ne $null -and $combo.Parent -eq $filterBar -and $sizeBox.Parent -eq $filterBar -and $filterBar.Parent -eq $listPane -and $choices.Parent.Parent -eq $listPane -and $combo.Parent -ne $filterRow -and $sizeBox.Parent -ne $filterRow -and @($browser.Controls.Find('ModelGroupFilter',$true)).Count -eq 1 -and @($browser.Controls.Find('ModelThumbnailSize',$true)).Count -eq 1)
        $browser.SetGridLayout($true)
        $sizeEvents=0;$sizeHandler=[Action]{ $script:sizeEvents++ }
        $browser.add_ThumbnailSizeChanged($sizeHandler)
        $storeOk=$true;$areaOk=$true;$growOk=$true;$prevArea=0;$stepLog=@()
        for($si=0;$si -lt $browser.ThumbnailSizeCount;$si++){
            $browser.ThumbnailSizeIndex=$si
            $tile=$browser.ThumbnailTileSize
            $area=$grid.ImageArea
            $requestSize=$browser.ThumbnailRequestSize
            $stepLog+=("{0} {1}x{2} area {3}x{4}" -f [DqixModelThumbnailSizes]::Names[$si],$tile.Width,$tile.Height,$area.Width,$area.Height)
            if($tile.Width -ne [DqixModelThumbnailSizes]::TileSize($si).Width -or $tile.Height -ne [DqixModelThumbnailSizes]::TileSize($si).Height -or $grid.TileWidth -ne $tile.Width -or $grid.TileHeight -ne $tile.Height -or $sizeBox.SelectedIndex -ne $si){$storeOk=$false}
            if($requestSize.Width -ne $area.Width -or $requestSize.Height -ne $area.Height){$storeOk=$false}
            if($area.Width -gt 256 -or $area.Height -gt 256 -or $area.Width -lt 40 -or $area.Height -lt 40){$areaOk=$false}
            if($si -gt 0 -and ($area.Width -le $prevArea -or $area.Height -le $prevArea)){$growOk=$false}
            $prevArea=$area.Width
        }
        Write-Host ("Thumbnail tile size steps: " + ($stepLog -join ', '))
        $browser.ThumbnailSizeIndex=0
        $smallArea=$grid.ImageArea
        $smallStoreW=$browser.ThumbnailRequestSize.Width;$smallStoreH=$browser.ThumbnailRequestSize.Height
        $browser.remove_ThumbnailSizeChanged($sizeHandler)
        $browser.ThumbnailSizeIndex=99
        $clampedTop=$browser.ThumbnailSizeIndex
        $browser.ThumbnailSizeIndex=0
        Assert 'Thumbnail size steps resize the grid and its store to the needed tile area' ($storeOk -and $areaOk -and $growOk)
        $captionLine=[Math]::Max(18,[Windows.Forms.TextRenderer]::MeasureText('Agjpqy',$grid.Font).Height+1)
        Assert 'Small thumbnail choice keeps the original 112x132 tile and asks the store only for that small image area' ($smallArea.Width -eq 102 -and $smallArea.Height -eq (132-12-$captionLine) -and $smallStoreW -eq $smallArea.Width -and $smallStoreH -eq $smallArea.Height -and $smallArea.Width -lt 222)
        Assert 'Thumbnail size change raises its event and clamps unknown indices' ($sizeEvents -eq 4 -and $clampedTop -eq ($browser.ThumbnailSizeCount-1))
        $browser.SetGridLayout($false)

        # --- Background prewarm: current page first, then remaining index contexts ---
        [PrewarmProbe]::Reset();[PrewarmProbe]::DelayMs=1
        $type.GetField('prewarmRenderer',$flags).SetValue($browser,[PrewarmProbe]::Renderer())
        $null=$filter.Invoke($browser,[object[]]@($null))
        $type.GetField('active',$flags).SetValue($browser,$true)
        $browser.RestartPrewarm()
        Pump { (-not $browser.PrewarmRunning) -and $browser.PrewarmGenerated -eq 130 } 'background prewarm completed'
        $order=[PrewarmProbe]::Snapshot()
        $start=[PrewarmProbe]::SnapshotStart()
        $firstPage=[string[]]@(0..99 | ForEach-Object { 'pw-{0:d3}' -f $_ })
        $offPage=[string[]]@(100..129 | ForEach-Object { 'pw-{0:d3}' -f $_ })
        $pageEarly=$true;$pageLateOk=$true;$offEarlyOk=$true
        for($i=0;$i -lt 130;$i++){
            $isPage=($firstPage -contains $start[$i]);$isOff=($offPage -contains $start[$i])
            if($i -lt 96 -and -not $isPage){$pageEarly=$false}
            if($i -lt 96 -and $isOff){$offEarlyOk=$false}
            if($isPage -and $i -ge 104){$pageLateOk=$false}
        }
        $unique=@($start | Sort-Object -Unique)
        Assert 'Prewarm starts every current-page thumbnail before off-page thumbnails' ($start.Length -eq 130 -and $order.Length -eq 130 -and $unique.Count -eq 130 -and $pageEarly -and $pageLateOk -and $offEarlyOk)
        Assert 'Prewarm skips rejected contexts and reports its counters' ($browser.PrewarmTotal -eq 130 -and $browser.PrewarmExamined -eq 130 -and $browser.PrewarmGenerated -eq 130 -and $browser.PrewarmSkipped -eq 0 -and ($order -notcontains 'pw-bad') -and ($start -notcontains 'pw-bad'))
        Assert 'Prewarm runs below normal priority' ([PrewarmProbe]::PrioritySeen -eq [Threading.ThreadPriority]::BelowNormal)
        Assert 'Prewarm puts generated masters in the shared thumbnail cache' ($browser.HasThumbnail('pw-000') -and $browser.HasThumbnail('pw-129'))

        # --- Suspend cancels a slow prewarm without waiting for all rows ---
        $type.GetField('active',$flags).SetValue($browser,$false)
        $browser.SetGridLayout($true)
        [PrewarmProbe]::Reset();[PrewarmProbe]::DelayMs=12
        $type.GetField('active',$flags).SetValue($browser,$true)
        $browser.RestartPrewarm()
        Pump { $browser.PrewarmRunning -and $browser.PrewarmExamined -ge 1 } 'slow prewarm started'
        $browser.Suspend()
        Pump { -not $browser.PrewarmRunning } 'slow prewarm stopped'
        Assert 'Suspend stops background prewarm promptly' ((-not $browser.PrewarmRunning) -and $browser.PrewarmGenerated -lt 130 -and $browser.ActiveWorkers -eq 0 -and (-not $browser.IsBusy))

        # --- UI responsiveness measurement while low-priority prewarm spins on CPU ---
        $index.Contexts.Clear()
        for($i=0;$i -lt 60;$i++){
            $context=[DqixModelContext]::new();$context.Id=('slow-{0:d2}' -f $i);$context.OriginalId=$context.Id;$context.Source="data/effect/slow-$i.nsbmd";$index.Contexts.Add($context)
        }
        $type.GetField('active',$flags).SetValue($browser,$false)
        $browser.SetGridLayout($false)
        $browser.UseSelectedTextureOnly($false)
        $null=$filter.Invoke($browser,[object[]]@($null))
        # A single frame over this limit is perceptible, but a loaded machine can
        # stall one or two frames. The guard is the share of frames over the limit
        # in each phase relative to the idle phase, not the single slowest frame.
        $iterations=80
        $slowFrameMs=50
        $allowedSlowFrames=[int][Math]::Floor($iterations*0.05)
        function MeasureUi([int]$Iterations){
            $scroll=New-Object 'System.Collections.Generic.List[double]'
            $select=New-Object 'System.Collections.Generic.List[double]'
            $clock=[Diagnostics.Stopwatch]::new()
            for($j=0;$j -lt $Iterations;$j++){
                $clock.Restart();$choices.TopIndex=($j % 10);[Windows.Forms.Application]::DoEvents();$scroll.Add($clock.Elapsed.TotalMilliseconds)
                $clock.Restart();$choices.SelectedIndex=($j % 5);[Windows.Forms.Application]::DoEvents();$select.Add($clock.Elapsed.TotalMilliseconds)
            }
            $scrollSorted=@($scroll|Sort-Object);$selectSorted=@($select|Sort-Object)
            [pscustomobject]@{ScrollMax=($scroll|Measure-Object -Maximum).Maximum;SelectMax=($select|Measure-Object -Maximum).Maximum;ScrollMedian=$scrollSorted[[int]($Iterations/2)];SelectMedian=$selectSorted[[int]($Iterations/2)];ScrollP90=$scrollSorted[[int][Math]::Floor(($Iterations-1)*0.9)];SelectP90=$selectSorted[[int][Math]::Floor(($Iterations-1)*0.9)];ScrollSlow=@($scroll|Where-Object {$_ -gt $slowFrameMs}).Count;SelectSlow=@($select|Where-Object {$_ -gt $slowFrameMs}).Count}
        }
        $baseline=MeasureUi $iterations
        [PrewarmProbe]::Reset();[PrewarmProbe]::DelayMs=2
        $type.GetField('prewarmRenderer',$flags).SetValue($browser,[PrewarmProbe]::Renderer())
        $type.GetField('active',$flags).SetValue($browser,$true)
        $browser.RestartPrewarm()
        Pump { $browser.PrewarmRunning -and $browser.PrewarmExamined -ge 1 } 'responsive prewarm started'
        $type.GetField('active',$flags).SetValue($browser,$false)
        $during=MeasureUi $iterations
        $generatedDuring=$browser.PrewarmGenerated
        $browser.Suspend(); Pump { -not $browser.PrewarmRunning } 'responsive prewarm cleanup'
        Write-Host ("Prewarm UI latency (80 scroll + 80 select, synthetic CPU-bound worker; slow = frame over {9}ms): idle scroll max {0:N1}ms median {1:N1}ms p90 {10:N1}ms slow {11}, select max {2:N1}ms median {3:N1}ms p90 {12:N1}ms slow {13}; prefetch scroll max {4:N1}ms median {5:N1}ms p90 {14:N1}ms slow {15}, select max {6:N1}ms median {7:N1}ms p90 {16:N1}ms slow {17}; background generated {8}/60" -f $baseline.ScrollMax,$baseline.ScrollMedian,$baseline.SelectMax,$baseline.SelectMedian,$during.ScrollMax,$during.ScrollMedian,$during.SelectMax,$during.SelectMedian,$generatedDuring,$slowFrameMs,$baseline.ScrollP90,$baseline.ScrollSlow,$baseline.SelectP90,$baseline.SelectSlow,$during.ScrollP90,$during.ScrollSlow,$during.SelectP90,$during.SelectSlow)
        Assert 'Background prewarm does not block the UI thread for scrolling or selection' ($generatedDuring -ge 1 -and ($during.ScrollSlow - $baseline.ScrollSlow) -le $allowedSlowFrames -and ($during.SelectSlow - $baseline.SelectSlow) -le $allowedSlowFrames)

        $browser.Suspend()
        Assert 'Suspended sections hold no workers' ($browser.ActiveWorkers -eq 0 -and !$browser.IsBusy -and (-not $browser.PrewarmRunning))
    }finally{if($browser -and !$browser.IsDisposed){$browser.Dispose()}}
    # Jay 2026-12-22 audit defect 4: the thumbnail framing fit loop must not oscillate to a
    # far-away distance on thin or wide outlines. These two synthetic fixtures copy the shape
    # ratios of the old blank cases: two small cards separated along the view depth (thin) and a
    # long thin ribbon seen end-on (wide). Both keep single-sided thumbnail culling and enable the
    # blank-only fallbacks.
    $noThumbTexture=[Func[DqixModelPart,DqixModelTexture]]{param($part) return $null}
    function Measure-FramedThumbnail($Mesh){
        $options=[DqixModelBrowser]::ThumbnailRasterOptions(44,44)
        $camera=[DqixModelThumbnailFraming]::Frame($Mesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
        $frame=[DqixModelFrame]::new(44,44,$options.BackgroundR,$options.BackgroundG,$options.BackgroundB)
        [void][DqixModelRasterizer]::Render($frame,$camera,$Mesh.Parts,$noThumbTexture,$options,[Threading.CancellationToken]::None)
        $count=0
        for($i=0;$i -lt $frame.Pixels.Length;$i+=4){if($frame.Pixels[$i] -ne $options.BackgroundB -or $frame.Pixels[$i+1] -ne $options.BackgroundG -or $frame.Pixels[$i+2] -ne $options.BackgroundR){$count++}}
        $boundsCenter=[Windows.Media.Media3D.Point3D]::new(0,0,0);$boundsRadius=0.0
        [DqixModelCameraBounds]::Fit($Mesh,[ref]$boundsCenter,[ref]$boundsRadius)
        $boundsCamera=[DqixModelCamera]::new();$boundsCamera.Center=$boundsCenter;$boundsCamera.Radius=$boundsRadius
        $boundsCamera.Yaw=[DqixModelThumbnailRecipe]::CanonicalYaw;$boundsCamera.Pitch=[DqixModelThumbnailRecipe]::CanonicalPitch;$boundsCamera.Fit(1.0)
        return [pscustomobject]@{Pixels=$count;Distance=$camera.Distance;BoundsDistance=$boundsCamera.Distance;BoundsRadius=$boundsRadius;Options=$options}
    }
    $thinFramePart=[DqixModelPart]::new();$thinFramePart.MaterialIndex=0;$thinFramePart.MaterialName='thin-cards';$thinFramePart.HasFlatColor=$true;$thinFramePart.FlatR=220;$thinFramePart.FlatG=140;$thinFramePart.FlatB=60;$thinFramePart.DoubleSided=$true
    foreach($p in @(@(-0.5085449,1.6943359,-6.1569824),@(-0.5085449,0.8894043,-6.1569824),@(0.44604492,0.8894043,-6.1569824),@(0.44604492,1.6943359,-6.1569824),@(-0.26245117,1.5285645,-6.2026367),@(-0.26245117,0.9157715,-6.2026367),@(0.20776367,0.9157715,-6.2026367),@(0.20776367,1.5285645,-6.2026367),@(3.7023926,1.6943359,-0.41088867),@(3.7023926,0.8894043,-0.41088867),@(4.6569824,0.8894043,-0.41088867),@(4.6569824,1.6943359,-0.41088867),@(3.9487305,1.5285645,-0.45629883),@(3.9487305,0.9157715,-0.45629883),@(4.4189453,0.9157715,-0.45629883),@(4.4189453,1.5285645,-0.45629883))){$thinFramePart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2,0,2,3,8,9,10,8,10,11,4,5,6,4,6,7,12,13,14,12,14,15)){$thinFramePart.Indices.Add($i)}
    $thinFrameMesh=[DqixModelMesh]::new();$thinFrameMesh.ModelName='synthetic-thin-cards';$thinFrameMesh.Parts.Add($thinFramePart)
    $wideFramePart=[DqixModelPart]::new();$wideFramePart.MaterialIndex=0;$wideFramePart.MaterialName='wide-ribbon';$wideFramePart.HasFlatColor=$true;$wideFramePart.FlatR=220;$wideFramePart.FlatG=140;$wideFramePart.FlatB=60;$wideFramePart.DoubleSided=$true
    foreach($p in @(@(11.847656,0,15.261719),@(3.850586,0,4.953125),@(9.981445,0.4951172,13.65625),@(3.4628906,0.4951172,5.2539063),@(11.055664,0,15.856445),@(3.0683594,0,5.5595703),@(12.928711,-0.4951172,17.456055),@(3.4628906,-0.4951172,5.2539063),@(11.847656,0,15.261719),@(3.850586,0,4.953125),@(-5.381836,0.4951172,-6.1484375),@(3.4628906,0.4951172,5.2539063),@(-4.9941406,0,-6.4492188),@(3.850586,0,4.953125),@(-5.381836,-0.4951172,-6.1484375),@(3.4628906,-0.4951172,5.2539063),@(-5.776367,0,-5.8427734),@(3.0683594,0,5.5595703),@(-5.381836,0.4951172,-6.1484375),@(3.4628906,0.4951172,5.2539063),@(11.847656,0,15.261719),@(9.981445,0.4951172,13.65625),@(12.928711,-0.4951172,17.456055),@(11.055664,0,15.856445),@(-5.381836,-0.4951172,-6.1484375),@(-5.776367,0,-5.8427734),@(-5.381836,0.4951172,-6.1484375),@(-4.9941406,0,-6.4492188))){$wideFramePart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,3,0,3,2,2,3,5,2,5,4,4,5,7,4,7,6,6,7,9,6,9,8,10,11,13,10,13,12,12,13,15,12,15,14,14,15,17,14,17,16,16,17,19,16,19,18,20,21,22,21,23,22,24,25,26,24,26,27)){$wideFramePart.Indices.Add($i)}
    $wideFrameMesh=[DqixModelMesh]::new();$wideFrameMesh.ModelName='synthetic-wide-ribbon';$wideFrameMesh.Parts.Add($wideFramePart)
    $thinFrame=Measure-FramedThumbnail $thinFrameMesh
    $wideFrame=Measure-FramedThumbnail $wideFrameMesh
    Write-Host ("Thumbnail framing regression 44x44: thin cards distance {0:N3} (bounds {1:N3}, radius {2:N3}) pixels {3}; wide ribbon distance {4:N3} (bounds {5:N3}, radius {6:N3}) pixels {7}" -f $thinFrame.Distance,$thinFrame.BoundsDistance,$thinFrame.BoundsRadius,$thinFrame.Pixels,$wideFrame.Distance,$wideFrame.BoundsDistance,$wideFrame.BoundsRadius,$wideFrame.Pixels)
    Assert 'Thin mesh thumbnail stays visible and uses the bounds fit instead of oscillating' ($thinFrame.Pixels -gt 0 -and $thinFrame.Options.Supersample -ge 1 -and [Math]::Abs($thinFrame.Distance-$thinFrame.BoundsDistance) -le [Math]::Max(1e-6,$thinFrame.BoundsDistance*1e-6) -and $thinFrame.Distance -gt $thinFrame.BoundsRadius*1.05)
    Assert 'Wide mesh thumbnail stays visible and uses the bounds fit instead of oscillating' ($wideFrame.Pixels -gt 0 -and [Math]::Abs($wideFrame.Distance-$wideFrame.BoundsDistance) -le [Math]::Max(1e-6,$wideFrame.BoundsDistance*1e-6) -and $wideFrame.Distance -gt $wideFrame.BoundsRadius*1.05)
    Assert 'List thumbnails keep single-sided culling and enable both blank-only fallbacks' ((-not $thinFrame.Options.TwoSided) -and $thinFrame.Options.HonorDoubleSided -and $thinFrame.Options.FallbackTwoSidedWhenBlank -and $thinFrame.Options.FallbackIgnoreAlphaWhenBlank -and (-not $wideFrame.Options.TwoSided) -and $wideFrame.Options.FallbackTwoSidedWhenBlank -and $wideFrame.Options.FallbackIgnoreAlphaWhenBlank)
    # --- Blank-model fallbacks (Jay 2026-12-23): turned camera for an edge-on shape, after the
    # existing fallbacks; a model that already shows pixels keeps its canonical pixels.
    function Count-NonBg($Frame){
        $n=0
        for($i=0;$i -lt $Frame.Pixels.Length;$i+=4){if($Frame.Pixels[$i] -ne $Frame.BackgroundB -or $Frame.Pixels[$i+1] -ne $Frame.BackgroundG -or $Frame.Pixels[$i+2] -ne $Frame.BackgroundR){$n++}}
        return $n
    }
    function Same-Pixels($A,$B){
        if($A.Pixels.Length -ne $B.Pixels.Length){return $false}
        for($i=0;$i -lt $A.Pixels.Length;$i++){if($A.Pixels[$i] -ne $B.Pixels[$i]){return $false}}
        return $true
    }
    function Model-Options([bool]$Turned,[bool]$IgnoreAlpha){
        $o=[DqixModelRasterOptions]::new()
        $o.TwoSided=$false;$o.HonorDoubleSided=$true;$o.FallbackTwoSidedWhenBlank=$true;$o.FallbackIgnoreAlphaWhenBlank=$IgnoreAlpha
        $o.FallbackTurnedYawWhenBlank=$Turned;$o.TurnedYaw=[DqixModelThumbnailRecipe]::TurnedYaw
        return $o
    }
    # Edge-on door plane: the 4790 shape, parallel to the forward ray at the canonical yaw 0.5.
    $doorPart=[DqixModelPart]::new();$doorPart.MaterialIndex=0;$doorPart.MaterialName='door-plane';$doorPart.HasFlatColor=$true;$doorPart.FlatR=200;$doorPart.FlatG=170;$doorPart.FlatB=90;$doorPart.DoubleSided=$true
    foreach($p in @(@(0,1.977,0),@(-0.567,1.977,-1.044),@(0,0,0),@(-0.567,0,-1.044))){$doorPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2,0,2,3)){$doorPart.Indices.Add($i)}
    $doorMesh=[DqixModelMesh]::new();$doorMesh.ModelName='synthetic-door-plane';$doorMesh.Parts.Add($doorPart)
    $doorCamera=[DqixModelThumbnailFraming]::Frame($doorMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $doorOff=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($doorOff,$doorCamera,$doorMesh.Parts,$noThumbTexture,(Model-Options $false $true),[Threading.CancellationToken]::None)
    $doorOn=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($doorOn,$doorCamera,$doorMesh.Parts,$noThumbTexture,(Model-Options $true $true),[Threading.CancellationToken]::None)
    $doorRef=[DqixModelFrame]::new(44,44,28,32,42);$doorRefCamera=[DqixModelCamera]::new();$doorRefCamera.Center=$doorCamera.Center;$doorRefCamera.Radius=$doorCamera.Radius;$doorRefCamera.Distance=$doorCamera.Distance;$doorRefCamera.Yaw=0.0;$doorRefCamera.Pitch=$doorCamera.Pitch
    [void][DqixModelRasterizer]::Render($doorRef,$doorRefCamera,$doorMesh.Parts,$noThumbTexture,(Model-Options $false $true),[Threading.CancellationToken]::None)
    Write-Host ("Edge-on door plane 44x44: fallback off {0} px, on {1} px, yaw 0 reference {2} px" -f (Count-NonBg $doorOff),(Count-NonBg $doorOn),(Count-NonBg $doorRef))
    Assert 'Edge-on shape is blank at the canonical yaw without the turned-camera fallback' ((Count-NonBg $doorOff) -eq 0 -and (-not $doorOff.HasVisibleGeometry))
    Assert 'Edge-on shape shows pixels at the turned yaw when the fallback is enabled' ((Count-NonBg $doorOn) -gt 0 -and $doorOn.HasVisibleGeometry)
    Assert 'The turned view is the yaw 0 view of the same camera' (Same-Pixels $doorOn $doorRef)
    Assert 'Thumbnail options enable the turned-camera fallback at yaw 0' ([DqixModelBrowser]::ThumbnailRasterOptions(44,44).FallbackTurnedYawWhenBlank -and [DqixModelBrowser]::ThumbnailRasterOptions(44,44).TurnedYaw -eq 0.0 -and [DqixModelBrowser]::ThumbnailRasterOptions(256,256).FallbackTurnedYawWhenBlank -and (-not ([DqixModelRasterOptions]::new().FallbackTurnedYawWhenBlank)))
    # A model that already shows pixels: the turned option never changes its pixels.
    $frontPart=[DqixModelPart]::new();$frontPart.MaterialIndex=0;$frontPart.MaterialName='front-triangle';$frontPart.HasFlatColor=$true;$frontPart.FlatR=210;$frontPart.FlatG=120;$frontPart.FlatB=60
    foreach($p in @(@(-1,-1,0),@(1,-1,0),@(0,1,0))){$frontPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
    foreach($i in @(0,1,2)){$frontPart.Indices.Add($i)}
    $frontMesh=[DqixModelMesh]::new();$frontMesh.ModelName='synthetic-front-triangle';$frontMesh.Parts.Add($frontPart)
    $frontCamera=[DqixModelThumbnailFraming]::Frame($frontMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $frontOff=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($frontOff,$frontCamera,$frontMesh.Parts,$noThumbTexture,(Model-Options $false $true),[Threading.CancellationToken]::None)
    $frontOn=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($frontOn,$frontCamera,$frontMesh.Parts,$noThumbTexture,(Model-Options $true $true),[Threading.CancellationToken]::None)
    Assert 'A model that already shows pixels keeps its canonical view and pixels' ((Count-NonBg $frontOff) -gt 0 -and (Same-Pixels $frontOn $frontOff))
    # Sparse sub-pixel model (the 3598 shape): a two-dimensional outline of tiny triangles that hit
    # no pixel centre is not edge-on, so the camera does not turn and the result stays blank.
    $sparsePart=[DqixModelPart]::new();$sparsePart.MaterialIndex=0;$sparsePart.MaterialName='sparse-quads';$sparsePart.HasFlatColor=$true;$sparsePart.FlatR=170;$sparsePart.FlatG=200;$sparsePart.FlatB=230;$sparsePart.DoubleSided=$true
    foreach($corner in @(@(-15,-15),@(15,-15),@(-15,15),@(15,15))){
        $base=$sparsePart.Positions.Count
        foreach($d in @(@(-0.01,-0.01),@(0.01,-0.01),@(0,0.01))){$sparsePart.Positions.Add([Windows.Media.Media3D.Point3D]::new($corner[0]+$d[0],$corner[1]+$d[1],0))}
        foreach($i in @(0,1,2)){$sparsePart.Indices.Add($base+$i)}
    }
    $sparseMesh=[DqixModelMesh]::new();$sparseMesh.ModelName='synthetic-sparse-subpixel';$sparseMesh.Parts.Add($sparsePart)
    $sparseCamera=[DqixModelThumbnailFraming]::Frame($sparseMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $sparseOff=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($sparseOff,$sparseCamera,$sparseMesh.Parts,$noThumbTexture,(Model-Options $false $true),[Threading.CancellationToken]::None)
    $sparseOn=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($sparseOn,$sparseCamera,$sparseMesh.Parts,$noThumbTexture,(Model-Options $true $true),[Threading.CancellationToken]::None)
    Write-Host ("Sparse sub-pixel quads 44x44: fallback off {0} px, turned option on {1} px" -f (Count-NonBg $sparseOff),(Count-NonBg $sparseOn))
    Assert 'A sparse sub-pixel model with a two-dimensional outline stays blank and never turns' ((Count-NonBg $sparseOff) -eq 0 -and (Count-NonBg $sparseOn) -eq 0 -and (-not $sparseOn.HasVisibleGeometry))
    # Alpha-0 data (invisible by design): the ignore-alpha fallback keeps its order and settles the
    # model at the canonical yaw before the turned-camera retry can run.
    $alphaFile=Join-Path $run 'alpha-zero.png'
    $alphaSource=New-Object Drawing.Bitmap(4,4,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try{
        for($y=0;$y -lt 4;$y++){for($x=0;$x -lt 4;$x++){$alphaSource.SetPixel($x,$y,[Drawing.Color]::FromArgb(0,200,40,60))}}
        $alphaSource.Save($alphaFile,[Drawing.Imaging.ImageFormat]::Png)
    }finally{$alphaSource.Dispose()}
    $alphaTexture=[DqixModelTexture]::FromFile($alphaFile)
    $alphaLookup=[Func[DqixModelPart,DqixModelTexture]]{param($part) return $alphaTexture}
    $alphaPart=[DqixModelPart]::new();$alphaPart.MaterialIndex=0;$alphaPart.MaterialName='alpha-zero';$alphaPart.HasAlpha=$true;$alphaPart.TexturePath=$alphaFile;$alphaPart.TextureSHA256=[DqixModelResources]::Hash($alphaFile,[Threading.CancellationToken]::None)
    foreach($p in @(@(-1,-1,0),@(1,-1,0),@(0,1,0))){$alphaPart.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]));$alphaPart.UV.Add((New-Object Windows.Point(0.5,0.5)))}
    foreach($i in @(0,1,2)){$alphaPart.Indices.Add($i)}
    $alphaMesh=[DqixModelMesh]::new();$alphaMesh.ModelName='synthetic-alpha-zero';$alphaMesh.Parts.Add($alphaPart)
    $alphaCamera=[DqixModelThumbnailFraming]::Frame($alphaMesh,[DqixModelThumbnailRecipe]::CanonicalYaw,[DqixModelThumbnailRecipe]::CanonicalPitch,44,44)
    $alphaNoIgnore=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($alphaNoIgnore,$alphaCamera,$alphaMesh.Parts,$alphaLookup,(Model-Options $true $false),[Threading.CancellationToken]::None)
    $alphaOff=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($alphaOff,$alphaCamera,$alphaMesh.Parts,$alphaLookup,(Model-Options $false $true),[Threading.CancellationToken]::None)
    $alphaOn=[DqixModelFrame]::new(44,44,28,32,42);[void][DqixModelRasterizer]::Render($alphaOn,$alphaCamera,$alphaMesh.Parts,$alphaLookup,(Model-Options $true $true),[Threading.CancellationToken]::None)
    Write-Host ("Alpha-0 triangle 44x44: no fallbacks {0} px, ignore-alpha {1} px, ignore-alpha + turned {2} px" -f (Count-NonBg $alphaNoIgnore),(Count-NonBg $alphaOff),(Count-NonBg $alphaOn))
    Assert 'Alpha-0 data stays blank without the ignore-alpha fallback even with the turned camera on' ((Count-NonBg $alphaNoIgnore) -eq 0)
    Assert 'Alpha-0 data is settled by the ignore-alpha fallback at the canonical yaw, before any turn' ((Count-NonBg $alphaOff) -gt 0 -and (Same-Pixels $alphaOn $alphaOff))
    # First-clip fallback pose (model 1237): the first clip's mid pose.
    $track=[DqixModelJointTrack]::new();$track.Joint=0;$track.Times=[double[]](0..14 | ForEach-Object { $_/30.0 });$track.Frames=New-Object 'Windows.Media.Media3D.Matrix3D[]' 15
    $clip=[DqixModelClip]::new();$clip.Name='ev-test';$clip.Duration=(14/30.0);$clip.Tracks.Add($track)
    $clipMesh=[DqixModelMesh]::new();$clipMesh.Clips.Add($clip)
    $at=[DqixModelSkin]::FirstClipFallbackTime($clipMesh)
    Assert 'First clip fallback uses the first clip mid pose' ([Math]::Abs($at-(7/30.0)) -lt 1e-9)
    $still=[DqixModelClip]::new();$still.Name='still';$still.Duration=0
    $stillMesh=[DqixModelMesh]::new();$stillMesh.Clips.Add($still)
    Assert 'A single-pose clip falls back to time 0' ([DqixModelSkin]::FirstClipFallbackTime($stillMesh) -eq 0)
    Assert 'A mesh without clips has no first-clip fallback pose' ([DqixModelSkin]::FirstClipFallbackTime([DqixModelMesh]::new()) -lt 0 -and [DqixModelSkin]::FirstClipFallbackTime($null) -lt 0)
    # Default clip contract (Jay 2026-12-27): first clip in the list, rest only when none.
    $twoClips=[DqixModelMesh]::new();$twoClips.Clips.Add($clip);$twoClips.Clips.Add($still)
    Assert 'Default clip index is the first clip when clips exist and -1 when none exist' ([DqixModelSkin]::DefaultClipIndex($twoClips) -eq 0 -and [DqixModelSkin]::DefaultClipIndex($stillMesh) -eq 0 -and [DqixModelSkin]::DefaultClipIndex([DqixModelMesh]::new()) -eq -1 -and [DqixModelSkin]::DefaultClipIndex($null) -eq -1)
    # Thumbnail pose rule (Jay 2026-12-27): exact "stand" clip preference and 0/50/80 times.
    $holdClip=[DqixModelClip]::new();$holdClip.Name='hold';$holdClip.Duration=0.2
    $standClip=[DqixModelClip]::new();$standClip.Name='stand';$standClip.Duration=(14/30.0);$standClip.Tracks.Add($track)
    $walkClip=[DqixModelClip]::new();$walkClip.Name='walk';$walkClip.Duration=0.2
    $poseClips=[DqixModelMesh]::new();$poseClips.Clips.Add($holdClip);$poseClips.Clips.Add($standClip);$poseClips.Clips.Add($walkClip)
    Assert 'Thumbnail clip selects the exact stand clip even when it is not first' ([DqixModelSkin]::ThumbnailClipIndex($poseClips) -eq 1 -and [DqixModelSkin]::ThumbnailClipIndex($twoClips) -eq 0 -and [DqixModelSkin]::ThumbnailClipIndex([DqixModelMesh]::new()) -eq -1 -and [DqixModelSkin]::ThumbnailClipIndex($null) -eq -1)
    $nearStand=[DqixModelMesh]::new();$nearStand.Clips.Add($holdClip)
    $upperClip=[DqixModelClip]::new();$upperClip.Name='Stand';$subClip=[DqixModelClip]::new();$subClip.Name='stand_idle'
    $nearStand.Clips.Add($upperClip);$nearStand.Clips.Add($subClip)
    Assert 'Thumbnail clip does not accept substring or case-folded stand names' ([DqixModelSkin]::ThumbnailClipIndex($nearStand) -eq 0)
    $lastTime=14/30.0
    Assert 'Thumbnail clip times are 0, 50% and 80% of the clip last sample' ([DqixModelSkin]::ClipFractionTime($poseClips,1,0) -eq 0 -and [Math]::Abs([DqixModelSkin]::ClipFractionTime($poseClips,1,0.5)-(0.5*$lastTime)) -lt 1e-12 -and [Math]::Abs([DqixModelSkin]::ClipFractionTime($poseClips,1,0.8)-(0.8*$lastTime)) -lt 1e-12 -and [DqixModelSkin]::ClipFractionTime($stillMesh,0,0.8) -eq 0)
    $matSince=[DqixModelMesh]::new();$matTrack2=[DqixModelMaterialTrack]::new();$matTrack2.Frames=16;$matSince.MaterialTracks.Add($matTrack2)
    Assert 'Material frame fractions map 16 frames to 0, 7 and 12' ([DqixModelSkin]::MaterialFrameAtFraction($matSince,0) -eq 0 -and [DqixModelSkin]::MaterialFrameAtFraction($matSince,0.5) -eq 7 -and [DqixModelSkin]::MaterialFrameAtFraction($matSince,0.8) -eq 12 -and [DqixModelSkin]::MaterialFrameAtFraction([DqixModelMesh]::new(),0.8) -eq 0)
    $timedClip=[DqixModelClip]::new();$timedClip.Name='timed';$timedClip.Duration=0.25
    $timedTrack=[DqixModelJointTrack]::new();$timedTrack.Joint=0;$timedTrack.Times=[double[]]@(0,0.05,0.10,0.15,0.20)
    $timedTrack.Frames=New-Object 'Windows.Media.Media3D.Matrix3D[]' 5
    $timedClip.Tracks.Add($timedTrack)
    Assert 'Clip material frame follows the clip rate and stays inside the frame count' ([DqixModelSkin]::ClipMaterialFrame($timedClip,0) -eq 0 -and [DqixModelSkin]::ClipMaterialFrame($timedClip,0.10) -eq 2 -and [DqixModelSkin]::ClipMaterialFrame($timedClip,9.0) -eq 4 -and [DqixModelSkin]::ClipMaterialFrame($still,0.10) -eq 0)
    $matMesh=[DqixModelMesh]::new();$matTrack=[DqixModelMaterialTrack]::new();$matTrack.Frames=16;$matMesh.MaterialTracks.Add($matTrack)
    $patClip=[DqixModelPatternClip]::new();$patClip.Frames=23;$matMesh.PatternClips.Add($patClip)
    Assert 'Material frame count covers both material tracks and pattern clips' ([DqixModelSkin]::MaterialFrameCount($matMesh) -eq 23 -and [DqixModelSkin]::MaterialFrameCount([DqixModelMesh]::new()) -eq 0 -and [DqixModelSkin]::MaterialFrameCount($null) -eq 0)
    # Blank animation fallback sampling (Jay 2026-12-28): original 0/50/80 order stays first,
    # fallback positions 4..12 run only after all existing checks fail, duplicate frame indices
    # are skipped, and at most 12 unique animation frame evaluations run.
    function Same-Fractions($A,$B){
        if($A.Length -ne $B.Length){return $false}
        for($i=0;$i -lt $A.Length;$i++){if([Math]::Abs([double]$A[$i]-[double]$B[$i]) -gt 1e-12){return $false}}
        return $true
    }
    $genType=[DqixThumbnailGenerator]
    $staticFlags=[Reflection.BindingFlags]'Static,Public,NonPublic'
    $thumbFractions=$genType.GetMethod('ThumbnailFractions',$staticFlags)
    $thumbFallback=$genType.GetMethod('ThumbnailFallbackFractions',$staticFlags)
    $uniqueFallback=$genType.GetMethod('UniqueFallbackFractions',$staticFlags)
    if($thumbFractions -eq $null -or $thumbFallback -eq $null -or $uniqueFallback -eq $null){throw 'Thumbnail fallback helpers were not found.'}
    $defaultChoice=[DqixThumbnailPoseChoice]::new()
    $origFractions=@($thumbFractions.Invoke($null,[object[]]@($defaultChoice)))
    $fbFractions=@($thumbFallback.Invoke($null,$null))
    $expectedFb=@(0.25,0.65,0.90,0.125,0.375,0.575,0.725,0.85,0.95)
    Assert 'Thumbnail sampling keeps 0/50/80 first, then the nine fallback positions, 12 unique maximum' ($origFractions.Length -eq 3 -and [Math]::Abs($origFractions[0]) -lt 1e-12 -and [Math]::Abs($origFractions[1]-0.5) -lt 1e-12 -and [Math]::Abs($origFractions[2]-0.8) -lt 1e-12 -and (Same-Fractions $fbFractions $expectedFb) -and ($origFractions.Length+$fbFractions.Length) -eq 12 -and @($origFractions+$fbFractions | Sort-Object -Unique).Count -eq 12)
    $explicitChoice=[DqixThumbnailPoseChoice]::new();$explicitChoice.FramePolicy='explicit';$explicitChoice.FrameFraction=0.4
    $explicitFractions=@($thumbFractions.Invoke($null,[object[]]@($explicitChoice)))
    Assert 'Explicit single-fraction policy keeps its one fraction and gains no fallback sampling' ((Same-Fractions $explicitFractions @(0.4)))
    $unique5=@($uniqueFallback.Invoke($null,[object[]]@([double[]]$origFractions,[double[]]$fbFractions,[int[]]@(0,2,3),[int[]]@(1,2,3,0,1,2,2,3,3))))
    Assert 'Fallback sampling skips duplicate frame indices on a 5-frame animation and keeps 25% only' ((Same-Fractions $unique5 @(0.25)))
    $unique4=@($uniqueFallback.Invoke($null,[object[]]@([double[]]$origFractions,[double[]]$fbFractions,[int[]]@(0,1,2),[int[]]@(0,1,2,0,1,1,2,2,2))))
    Assert 'Fallback sampling skips every duplicate index on a 4-frame animation' ($unique4.Length -eq 0)
    $orig16=@($origFractions | ForEach-Object {[DqixModelSkin]::MaterialFrameAtFraction($matSince,$_)})
    $fb16=@($fbFractions | ForEach-Object {[DqixModelSkin]::MaterialFrameAtFraction($matSince,$_)})
    $unique16=@($uniqueFallback.Invoke($null,[object[]]@([double[]]$origFractions,[double[]]$fbFractions,[int[]]$orig16,[int[]]$fb16)))
    $expected16=@(0.25,0.65,0.90,0.125,0.375,0.575,0.725,0.95)
    Assert '16-frame material fallback skips the duplicate 85% frame and keeps the other eight in order' ((Same-Fractions $unique16 $expected16))
    # End-to-end pose rule on a synthetic scale-animated clip: only the listed frame is visible
    # and the rest pose is blank, so visibility must come from the sampled clip frame.
    function New-ScaleClipMesh([int]$Frames,[int]$VisibleFrame){
        $mesh=[DqixModelMesh]::new();$mesh.ModelName=('synthetic-scale-clip-{0}-{1}' -f $Frames,$VisibleFrame)
        $mesh.InstanceWorld=[Windows.Media.Media3D.Matrix3D]::Identity
        $part=[DqixModelPart]::new();$part.MaterialIndex=0;$part.MaterialName='scale-triangle';$part.HasFlatColor=$true
        $part.FlatR=220;$part.FlatG=140;$part.FlatB=60;$part.DoubleSided=$true
        foreach($p in @(@(-1,-1,0),@(1,-1,0),@(0,1,0))){$part.Positions.Add([Windows.Media.Media3D.Point3D]::new($p[0],$p[1],$p[2]))}
        foreach($i in @(0,1,2)){$part.Indices.Add($i)}
        $mesh.Parts.Add($part)
        $mesh.JointNames.Add('root');$mesh.Joints=1
        $mesh.JointParent=[int[]]@(-1)
        $mesh.BindPositions=$part.Positions.ToArray()
        $zero=[Windows.Media.Media3D.Matrix3D]::Identity
        $zero.M11=0;$zero.M12=0;$zero.M13=0;$zero.M14=0
        $zero.M21=0;$zero.M22=0;$zero.M23=0;$zero.M24=0
        $zero.M31=0;$zero.M32=0;$zero.M33=0;$zero.M34=0
        $identity=[Windows.Media.Media3D.Matrix3D]::Identity
        $mesh.JointRestLocal=[Windows.Media.Media3D.Matrix3D[]]@($zero)
        $mesh.JointStaticAbove=[Windows.Media.Media3D.Matrix3D[]]@($identity)
        $mesh.JointInverseBind=[Windows.Media.Media3D.Matrix3D[]]@($identity)
        $mesh.InfluenceCount=[int[]]@(1,1,1)
        $mesh.InfluenceJoint=New-Object 'int[]' 15
        $mesh.InfluenceWeight=[double[]]@(1,0,0,0,0, 1,0,0,0,0, 1,0,0,0,0)
        $clip=[DqixModelClip]::new();$clip.Name='stand'
        $track=[DqixModelJointTrack]::new();$track.Joint=0
        $track.Times=New-Object 'double[]' $Frames
        $track.Frames=New-Object 'Windows.Media.Media3D.Matrix3D[]' $Frames
        for($f=0;$f -lt $Frames;$f++){
            $track.Times[$f]=$f/30.0
            if($f -eq $VisibleFrame){$track.Frames[$f]=$identity}else{$track.Frames[$f]=$zero}
        }
        $clip.Duration=$track.Times[$Frames-1];$clip.Tracks.Add($track);$mesh.Clips.Add($clip)
        return $mesh
    }
    $renderPose=$genType.GetMethods($staticFlags) | Where-Object { $_.Name -eq 'RenderConverterPose' -and $_.GetParameters().Length -eq 11 } | Select-Object -First 1
    if($renderPose -eq $null){throw 'RenderConverterPose 11-parameter overload was not found.'}
    $poseRealOptions=[DqixModelBrowser]::ThumbnailRasterOptions(44,44)
    $poseIgnoreOptions=[DqixModelBrowser]::ThumbnailRasterOptions(44,44)
    function Invoke-PoseRender($Mesh){
        $a=[object[]]@($Mesh,44,44,$poseRealOptions,$poseIgnoreOptions,[double][DqixModelThumbnailRecipe]::CanonicalYaw,[double][DqixModelThumbnailRecipe]::CanonicalPitch,45.0,[Threading.CancellationToken]::None,$null,0)
        $frame=$renderPose.Invoke($null,$a)
        return [pscustomobject]@{Frame=$frame;Pose=$a[9];Evals=[int]$a[10]}
    }
    $takeFirst=Invoke-PoseRender (New-ScaleClipMesh 100 0)
    Assert 'Animation visible at 0% succeeds with one frame evaluation and no fallback' ($takeFirst.Frame.HasVisibleGeometry -and (Count-NonBg $takeFirst.Frame) -gt 0 -and $takeFirst.Evals -eq 1 -and $takeFirst.Pose.PoseKind -eq 'clip' -and $takeFirst.Pose.FrameFraction -eq 0 -and $takeFirst.Pose.FrameAttempt -eq 0)
    $takeMid=Invoke-PoseRender (New-ScaleClipMesh 100 49)
    Assert 'Animation visible at 50% succeeds with two frame evaluations and no fallback' ($takeMid.Frame.HasVisibleGeometry -and $takeMid.Evals -eq 2 -and [Math]::Abs($takeMid.Pose.FrameFraction-0.5) -lt 1e-12 -and $takeMid.Pose.FrameAttempt -eq 1)
    $takeFallback=Invoke-PoseRender (New-ScaleClipMesh 100 12)
    Assert 'Blank 0/50/80 clip is caught at fallback position 7 (12.5%) after positions 4-6 fail' ($takeFallback.Frame.HasVisibleGeometry -and (Count-NonBg $takeFallback.Frame) -gt 0 -and $takeFallback.Evals -eq 7 -and [Math]::Abs($takeFallback.Pose.FrameFraction-0.125) -lt 1e-12 -and $takeFallback.Pose.FrameAttempt -eq 6 -and $takeFallback.Pose.PoseKind -eq 'clip' -and $takeFallback.Pose.ClipName -eq 'stand')
    $takeLast=Invoke-PoseRender (New-ScaleClipMesh 100 94)
    Assert 'Fallback order reaches 95% last and uses at most 12 unique frame evaluations' ($takeLast.Frame.HasVisibleGeometry -and $takeLast.Evals -eq 12 -and [Math]::Abs($takeLast.Pose.FrameFraction-0.95) -lt 1e-12 -and $takeLast.Pose.FrameAttempt -eq 11)
    $shortSkip=Invoke-PoseRender (New-ScaleClipMesh 4 3)
    Assert 'Short 4-frame clip skips all duplicate fallback indices and keeps the old blank result' ((-not $shortSkip.Frame.HasVisibleGeometry) -and (Count-NonBg $shortSkip.Frame) -eq 0 -and $shortSkip.Evals -eq 3 -and $shortSkip.Pose.PoseKind -eq 'rest')
    $helperSha=[Security.Cryptography.SHA256]::Create()
    try{foreach($name in $helpers){$after=[BitConverter]::ToString($helperSha.ComputeHash([IO.File]::ReadAllBytes(((Resolve-DqixHelper $name))))).Replace('-','');Assert "Helper unchanged during tests: $name" ($after -ceq $hashes[$name])}}finally{$helperSha.Dispose()}
    [pscustomobject]@{Status='passed';Checks=$checks.Count;Tests=$checks;HelperHashes=$hashes;Qualification='M2 fixture coverage: recipe keys, failure sentinels, bounded/cancellable work, list/grid parity, shared appearance, item states. No ROM conversion runs.'}|
        ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $run 'completion.json') -Encoding UTF8
    Write-Output "PASS: $($checks.Count) checks. Receipt: $(Join-Path $run 'completion.json')"
}finally{
    Clear-DqixTestRun -Path $run -Quiet
}
