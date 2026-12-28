[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Fresh PowerShell 5.1 STA process required.' }
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\ts-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($run)
Write-Host "Evidence: $run"
$helpers=@('DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixAllFilesBrowser.cs','DqixWork.cs','DqixArchiveExtraction.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixMovieTools.cs','DqixMobiclip.cs','DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixCollision.cs','DqixCollisionView.cs','DqixResearchWindow.cs','DqixGameplayData.cs')
$wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
$refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',(Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$assembly=Join-Path $run 'helpers.dll'
$helpers | ForEach-Object { Get-FileHash ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })) } | Select-Object Path,Hash | ConvertTo-Json | Set-Content (Join-Path $run 'source-hashes.json')
. "$PSScriptRoot\DqixHostCompile.ps1"
Add-DqixHostAppTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($helpers | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) }) }) -References $refs -OutputAssembly $assembly
Add-Type -Path $assembly
Add-Type -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core',$assembly) -TypeDefinition @'
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
public sealed class ShutdownFixture : IDisposable {
    public readonly ManualResetEvent Started = new ManualResetEvent(false), Release = new ManualResetEvent(false);
    public int Running, Queued, TimedOut, Cleaned, CallbackRan, CallbackTimedOut;
    public int TimeoutMilliseconds = 5000;
    public string Pending, Marker;
    public Bitmap Factory(CancellationToken token) {
        Interlocked.Exchange(ref Running, 1);
        try {
            File.WriteAllText(Pending, "tiny task-owned synthetic staging"); Started.Set();
            int signalled = WaitHandle.WaitAny(new WaitHandle[] { Release, token.WaitHandle }, TimeoutMilliseconds);
            if (signalled == WaitHandle.WaitTimeout) { TimedOut = 1; throw new TimeoutException("Fixture gate timed out"); }
            token.ThrowIfCancellationRequested();
            File.WriteAllText(Marker, "factory completed"); return new Bitmap(2,2);
        } finally { File.Delete(Pending); Cleaned = 1; Interlocked.Exchange(ref Running, 0); }
    }
    public Bitmap Legacy() { return Factory(CancellationToken.None); }
    public void Start(DqixThumbnailStore store, string key) { store.RequestCancellable(key, Factory); }
    public void StartReentrant(DqixThumbnailStore store) {
        store.RequestCancellable("active", delegate(CancellationToken token) {
            using (token.Register(delegate {
                Thread reader = new Thread(delegate() { int count = store.QueuedCount; CallbackRan = 1; });
                reader.IsBackground = true; reader.Start();
                if (!reader.Join(1000)) CallbackTimedOut = 1;
            })) { return Factory(token); }
        });
    }
    public void StartLegacy(DqixThumbnailStore store) { store.Request("legacy", Legacy); }
    public void ReleaseAfter(int milliseconds) { ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(milliseconds); Release.Set(); }); }
    public static void Seed(DqixThumbnailStore store) { store.Request("seed", delegate { return new Bitmap(2,2); }); }
    public static int Width(Bitmap image) { return image.Width; }
    public static int PaintAcquisitions;
    public static void BindPaint(DqixTileGallery gallery, DqixThumbnailStore store) {
        gallery.TilePainted += delegate(DqixTileItem tile) { Interlocked.Increment(ref PaintAcquisitions); tile.Image = store.Get("seed"); };
    }
    public static void PaintList(DqixThumbnailStore store) {
        using (Bitmap target = new Bitmap(160,60)) using (Graphics graphics = Graphics.FromImage(target))
            DqixThumbnailList.PaintRow(new System.Windows.Forms.DrawItemEventArgs(graphics,
                System.Drawing.SystemFonts.DefaultFont, new Rectangle(0,0,160,52), 0,
                System.Windows.Forms.DrawItemState.None), new DqixPreviewAppearance(),
                store.Get("seed"), "Synthetic", "shutdown", false,
                System.Windows.Forms.CheckState.Unchecked, null, false);
    }
    public void Enqueue(DqixThumbnailStore store) { store.Request("queued", delegate { Interlocked.Increment(ref Queued); return new Bitmap(2,2); }); }
    public static void Exceptional(DqixThumbnailStore store) {
        store.RequestCancellable("exception", delegate(CancellationToken t) { throw new IOException("expected synthetic failure"); });
        store.RequestCancellable("cancel", delegate(CancellationToken t) { throw new OperationCanceledException(); });
    }
    public static object Field(object obj, string name) { return obj.GetType().GetField(name, BindingFlags.NonPublic|BindingFlags.Instance).GetValue(obj); }
    public void Dispose() { Started.Dispose(); Release.Dispose(); }
}
'@
$script:checks=0
function Check([bool]$ok,[string]$name) { if(!$ok){throw "FAIL: $name"}; $script:checks++; Write-Host "PASS: $name" }
function Gate([string]$name) { $g=[ShutdownFixture]::new(); $g.Pending=Join-Path $run ($name+'.pending'); $g.Marker=Join-Path $run ($name+'.done'); $gates.Add($g); return $g }
function Started($g) { if(!$g.Started.WaitOne(3000)){throw 'Fixture failed to enter factory within 3 seconds'} }
function Idle($s) { $clock=[Diagnostics.Stopwatch]::StartNew();while(!$s.IsQuiescent -and $clock.ElapsedMilliseconds -lt 3000){Start-Sleep -Milliseconds 5};if(!$s.IsQuiescent){throw 'Fixture seed failed to drain within 3 seconds'} }
function DrawTile($gallery,$tile) {
    $target=[Drawing.Bitmap]::new(200,200);$graphics=[Drawing.Graphics]::FromImage($target)
    try { $gallery.GetType().GetMethod('Draw',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($gallery,@($graphics,0,$tile,[Drawing.Rectangle]::new(0,0,112,132),$false)) | Out-Null }
    finally { $graphics.Dispose();$target.Dispose() }
}
function PaintGallery($gallery) {
    $target=[Drawing.Bitmap]::new(200,200);$graphics=[Drawing.Graphics]::FromImage($target)
    try { $gallery.GetType().GetMethod('OnPaint',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($gallery,@([Windows.Forms.PaintEventArgs]::new($graphics,[Drawing.Rectangle]::new(0,0,200,200)))) | Out-Null }
    finally { $graphics.Dispose();$target.Dispose() }
}
$gates=[Collections.Generic.List[object]]::new();$stores=[Collections.Generic.List[object]]::new()
$browser=$null;$viewer=$null;$paintForm=$null
try {
    $store=[DqixThumbnailStore]::new($null,8,8);$stores.Add($store)
    $g=Gate 'active';$g.StartReentrant($store);Started $g;$g.Enqueue($store)
    Check ($store.ActiveWorkers -gt 0 -and !$store.IsQuiescent) 'active factory is observable without a UI owner'
    $store.BeginShutdown()
    Check ($store.WaitForShutdown(3000)) 'token-aware factory cancels and drains without pumping UI callbacks'
    Check ($g.CallbackRan -eq 1 -and $g.CallbackTimedOut -eq 0) 'cancellation callback can acquire store gate from another thread; cancellation holds no store lock'
    Check ($g.Cleaned -eq 1 -and !(Test-Path $g.Pending) -and !(Test-Path $g.Marker)) 'staging finally cleaned before successful shutdown; no completion write'
    Check ($g.Queued -eq 0 -and $store.QueuedCount -eq 0) 'queued factories are dropped'
    $g.Enqueue($store);$store.Dispose();$store.Dispose()
    Check ($store.WaitForShutdown(100) -and $g.Queued -eq 0) 'new requests rejected and repeated disposal safe'
    Start-Sleep -Milliseconds 75
    Check (!(Test-Path $g.Marker)) 'no post-success-shutdown writes'

    $legacy=[DqixThumbnailStore]::new($null,8,8);$stores.Add($legacy)
    [ShutdownFixture]::Seed($legacy)
    $watch=[Diagnostics.Stopwatch]::StartNew();while(!$legacy.IsQuiescent -and $watch.ElapsedMilliseconds -lt 3000){Start-Sleep -Milliseconds 5}
    Check ($null -ne $legacy.Get('seed')) 'legacy fixture has cached bitmap before active work'
    $seedBeforeShutdown=$legacy.Get('seed')
    $l=Gate 'legacy';$l.StartLegacy($legacy);Started $l
    $legacy.Dispose()
    Check (!$legacy.WaitForShutdown(30) -and !$legacy.IsQuiescent -and $legacy.ActiveWorkers -gt 0) 'noncancellable compatibility has honest bounded timeout; Dispose is not drain'
    Check ([ShutdownFixture]::Width($seedBeforeShutdown) -gt 0 -and ([ShutdownFixture]::Field($legacy,'ready')).Count -eq 1) 'store retains cached bitmap until active factory exits'
    Check ($null -eq $legacy.Get('seed')) 'active shutdown store cannot hand a new borrowed bitmap to paint'
    [void]$l.Release.Set()
    Check ($legacy.WaitForShutdown(3000) -and $l.Cleaned -eq 1) 'legacy finally finishes before eventual successful drain'
    Check ($null -eq $legacy.Get('seed') -and ([ShutdownFixture]::Field($legacy,'ready')).Count -eq 0) 'store clears cached bitmap memory after factory exit'
    $exception=[DqixThumbnailStore]::new($null,8,8);$stores.Add($exception)
    [ShutdownFixture]::Exceptional($exception)
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while(!$exception.IsQuiescent -and $watch.ElapsedMilliseconds -lt 3000){Start-Sleep -Milliseconds 5}
    Check ($exception.IsQuiescent -and $exception.IsFailed('exception') -and !$exception.IsFailed('cancel')) 'exception and cancellation paths both complete pump'
    Check ($exception.WaitForShutdown(3000)) 'exception path shutdown drains'

    $libraryRoot=Join-Path $run 'library';[void][IO.Directory]::CreateDirectory($libraryRoot)
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$libraryRoot,[string[]]@())
    $options=[DqixModelOptions]::new();$options.Workspace=$run;$options.CacheDirectory=Join-Path $run 'cache'
    # The model resources require a converter file. This suite drives thumbnails only, so it names a
    # placeholder; no conversion runs and VerifyCode (which hashes the real build) is never reached.
    $placeholderTool=Join-Path $run 'apicula.exe';[IO.File]::WriteAllText($placeholderTool,'placeholder');$options.ConverterPath=$placeholderTool
    foreach($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) { $options.HelperHashes.Add($name,(Get-FileHash ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }))).Hash) }
    $browser=[DqixModelBrowser]::new($library,$options);$browser.SetGridLayout($true)
    $list=[ShutdownFixture]::Field($browser,'listThumbs');$grid=[ShutdownFixture]::Field($browser,'gridThumbs');$cache=[ShutdownFixture]::Field($browser,'thumbCache')
    $cache.PutMemory('retained',[Drawing.Bitmap]::new(2,2))
    foreach($pair in @(@('list',$list),@('grid',$grid))) {
        $stores.Add($pair[1]);$b=Gate $pair[0]
        if($pair[0] -eq 'grid'){$b.StartLegacy($pair[1]);$retiredGate=$b}else{$b.Start($pair[1],'active')}
        Started $b
    }
    $gallery=[ShutdownFixture]::Field($browser,'modelGrid');$gallery.TileWidth+=20;$browser.SetGridLayout($true)
    $current=[ShutdownFixture]::Field($browser,'gridThumbs');$stores.Add($current)
    $currentGate=Gate 'current-grid';$currentGate.Start($current,'current');Started $currentGate
    Check (![object]::ReferenceEquals($grid,$current) -and $browser.ActiveWorkers -ge 3 -and !$browser.IsQuiescent) 'layout resize tracks active retired grid alongside list/current grid workers'
    $browser.BeginCloseDrain() # Retires list/grid, creates usable replacements, tracks old pumps.
    Check (![object]::ReferenceEquals($grid,[ShutdownFixture]::Field($browser,'gridThumbs'))) 'real close preflight replaces and tracks retired grid store'
    Check (!$browser.WaitForShutdown(30) -and !$browser.IsQuiescent) 'retired noncancellable grid prevents false browser quiescence'
    [void]$retiredGate.Release.Set()
    Check ($browser.WaitForShutdown(3000)) 'browser drains list, current grid and retired stores'
    $browser.Dispose();$browser.Dispose()
    Check ($browser.IsDisposed -and $browser.IsQuiescent -and $null -eq $cache.GetMemory('retained')) 'browser releases bitmap memory only after drain; repeated dispose safe'
    foreach($s in @($list,$grid)) { Check ([bool][ShutdownFixture]::Field($s,'disposed') -and $s.IsQuiescent) 'owned retired store shutdown completed' }

    # Direct disposal must retain control/cache resources if an incompatible factory times out.
    $browser=[DqixModelBrowser]::new($library,$options)
    $list=[ShutdownFixture]::Field($browser,'listThumbs');$stores.Add($list)
    $cache=[ShutdownFixture]::Field($browser,'thumbCache');$cache.PutMemory('safety',[Drawing.Bitmap]::new(2,2))
    $t=Gate 'timeout';$t.StartLegacy($list);Started $t
    $incomplete=$false
    try { $browser.Dispose() } catch { $incomplete=$_.Exception.ToString().Contains('shutdown incomplete') }
    Check ($incomplete -and !$browser.IsDisposed -and !$browser.IsQuiescent -and $null -ne $cache.GetMemory('safety')) 'timeout explicitly reports incomplete disposal and retains safety resources'
    [void]$t.Release.Set();Check ($browser.WaitForShutdown(3000)) 'timed-out browser can finish drain and retry disposal'
    $browser.Dispose()

    # Independent-review P2 reproduction: idle seeded real model grid, unrelated
    # blocked list factory, failed final shutdown, then the actual private gallery Draw.
    $browser=[DqixModelBrowser]::new($library,$options);$browser.SetGridLayout($true)
    $paintForm=[Windows.Forms.Form]::new();$paintForm.Controls.Add($browser);$paintForm.Show();[Windows.Forms.Application]::DoEvents()
    $gallery=[ShutdownFixture]::Field($browser,'modelGrid');$grid=[ShutdownFixture]::Field($browser,'gridThumbs');$stores.Add($grid)
    $list=[ShutdownFixture]::Field($browser,'listThumbs');$stores.Add($list)
    [ShutdownFixture]::Seed($grid);Idle $grid
    $tile=[DqixTileItem]::new();$tile.Title='Seeded model';$tile.Image=$grid.Get('seed');$gallery.Items.Add($tile);$gallery.Finish()
    Check ($null -ne $tile.Image) 'P2 fixture uses a real model grid with a borrowed seeded bitmap'
    $paintGate=Gate 'model-paint';$paintGate.StartLegacy($list);Started $paintGate
    Check (!$browser.WaitForShutdown(30) -and !$browser.IsDisposed) 'unrelated legacy list worker keeps seeded model browser retained after failed wait'
    Check ($null -eq $tile.Image -and $null -eq $grid.Get('seed')) 'final model shutdown detaches idle-grid borrowers before store release'
    DrawTile $gallery $tile
    Check ($null -eq $tile.Image) 'actual model gallery Draw succeeds after failed shutdown wait'
    $paintGate.ReleaseAfter(80);$watch.Restart()
    do { [Windows.Forms.Application]::DoEvents();DrawTile $gallery $tile;Start-Sleep -Milliseconds 5 } while(!$browser.IsQuiescent -and $watch.ElapsedMilliseconds -lt 3000)
    DrawTile $gallery $tile
    Check ($browser.IsQuiescent -and $paintGate.Cleaned -eq 1 -and $null -eq $tile.Image) 'retained model form paints safely while blocked worker completes with messages pumped'
    $browser.Dispose();$paintForm.Dispose();$paintForm=$null

    # Maps/fonts/symbols all use sibling list/gallery controls, sometimes hidden.
    # Exercise that shared topology with actual galleries and owner-draw list painter;
    # no pinned font/symbol package or ROM data is needed to seed synthetic images.
    $viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
    $viewer.Show();[Windows.Forms.Application]::DoEvents()
    $paintPairs=[Collections.Generic.List[object]]::new()
    foreach($section in @('Map','Font','Symbol')) {
        $container=[Windows.Forms.Panel]::new();$container.Visible=$false;$viewer.Controls.Add($container)
        $owner=[Windows.Forms.ListBox]::new();$container.Controls.Add($owner);[void]$owner.Handle
        $gallery=[DqixTileGallery]::new();$gallery.Name=$section+'Tiles';$container.Controls.Add($gallery)
        $s=[DqixThumbnailStore]::new($owner,8,8);$stores.Add($s)
        [ShutdownFixture]::Seed($s);Idle $s
        $tile=[DqixTileItem]::new();$tile.Title=$section;$tile.Image=$s.Get('seed');$gallery.Items.Add($tile)
        [ShutdownFixture]::BindPaint($gallery,$s)
        $paintPairs.Add(@($s,$gallery,$tile))
    }
    $sharedGate=Gate 'shared-paint';$sharedGate.StartLegacy($paintPairs[0][0]);Started $sharedGate
    Check (!$viewer.WaitForThumbnailShutdown(30) -and !$viewer.IsDisposed) 'viewer shared-store final wait fails honestly with a live legacy worker'
    foreach($pair in $paintPairs) {
        Check ($null -eq $pair[2].Image -and $null -eq $pair[0].Get('seed')) ($pair[2].Title+' hidden sibling gallery detached and later list borrow rejected')
        DrawTile $pair[1] $pair[2];PaintGallery $pair[1];[ShutdownFixture]::PaintList($pair[0])
        Check ($null -eq $pair[2].Image) ($pair[2].Title+' actual gallery and list painters succeed during shutdown retention')
        $pair[1].Visible=$true;$pair[1].Parent.Visible=$true
    }
    $sharedGate.ReleaseAfter(80);$watch.Restart()
    do {
        [Windows.Forms.Application]::DoEvents()
        foreach($pair in $paintPairs){DrawTile $pair[1] $pair[2];PaintGallery $pair[1];[ShutdownFixture]::PaintList($pair[0])}
        Start-Sleep -Milliseconds 5
    }while(!$viewer.ThumbnailWorkIsQuiescent -and $watch.ElapsedMilliseconds -lt 3000)
    Check ($viewer.ThumbnailWorkIsQuiescent -and $sharedGate.Cleaned -eq 1) 'shared active store completes safely while retained viewer messages and painters run'
    Check ([ShutdownFixture]::PaintAcquisitions -ge $paintPairs.Count) 'actual OnPaint/TilePainted callbacks exercised for every shared sibling gallery'
    foreach($pair in $paintPairs){Check ($null -eq $pair[2].Image -and $null -eq $pair[0].Get('seed')) ($pair[2].Title+' paint callbacks cannot reacquire shutdown images after worker drain')}
    $viewer.Dispose()

    # Exercise the actual main-form research Cancel contract, with an active thumbnail.
    $viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
    $panel=[ShutdownFixture]::Field($viewer,'researchPanel')
    $panel.DefaultPortableRoot=Join-Path $run 'projects'
    $viewer.Show();[Windows.Forms.Application]::DoEvents()
    $panel.Controls.Find('ProjectName',$true)[0].Text='Shutdown regression'
    $newProject=$panel.Controls.Find('NewProject',$true)[0]
    for($parent=$newProject.Parent;$null -ne $parent;$parent=$parent.Parent){if($parent -is [Windows.Forms.TabPage]){$parent.Parent.SelectedTab=$parent}}
    [Windows.Forms.Application]::DoEvents();$newProject.PerformClick()
    Check ($null -ne $panel.Session) ('synthetic research session opens under lease: '+$panel.StatusText)
    . "$PSScriptRoot\..\tests\workbench\ResearchFixture.ps1"
    $panel.Session.SelectAsset('synthetic:shutdown','Synthetic shutdown fixture')
    $panel.Session.Propose('synthetic','shutdown draft','fixture',(New-ResearchFixturePin)) | Out-Null
    $session=$panel.Session
    $leasePath=Join-Path $session.ProjectDirectory 'project.lock'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Cancel}
    $mb=[DqixModelBrowser]::new($library,$options)
    $viewer.GetType().GetProperty('ModelBrowser').GetSetMethod($true).Invoke($viewer,@($mb)) | Out-Null
    $list=[ShutdownFixture]::Field($mb,'listThumbs');$stores.Add($list)
    $c=Gate 'cancel-close';$c.Start($list,'active');Started $c
    $viewer.Close()
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do { [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 10 } while(!$viewer.Enabled -and $watch.ElapsedMilliseconds -lt 3500)
    Check (!$viewer.IsDisposed -and $viewer.Enabled -and [object]::ReferenceEquals($session,$panel.Session) -and $session.Dirty -and (Test-Path $leasePath)) 'user Cancel leaves viewer enabled, research draft and project lease intact'
    $replacement=[ShutdownFixture]::Field($mb,'listThumbs');$stores.Add($replacement)
    $closeTimeout=Gate 'close-timeout';$closeTimeout.TimeoutMilliseconds=8000;$closeTimeout.StartLegacy($replacement);Started $closeTimeout
    $viewer.Close();$watch.Restart()
    do{[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 10}while(!$viewer.Enabled -and $watch.ElapsedMilliseconds -lt 6000)
    Check (!$viewer.IsDisposed -and $viewer.Enabled -and !$mb.IsQuiescent -and [object]::ReferenceEquals($session,$panel.Session) -and $session.Dirty -and (Test-Path $leasePath) -and ([ShutdownFixture]::Field($viewer,'status')).Text.Contains('Shutdown incomplete')) 'main-form deadline reports incomplete close and retains usable viewer, research draft and lease'
    [void]$closeTimeout.Release.Set();$watch.Restart()
    while(!$mb.IsQuiescent -and $watch.ElapsedMilliseconds -lt 3000){Start-Sleep -Milliseconds 5}
    Check ($mb.IsQuiescent -and $closeTimeout.TimedOut -eq 0) 'timed-out close factory actually drains before fixture deadline'
    $replacement=[ShutdownFixture]::Field($mb,'listThumbs');$stores.Add($replacement)
    $r=Gate 'resumed';$r.Start($replacement,'resumed');Started $r;[void]$r.Release.Set()
    $watch.Restart();while(!$replacement.IsQuiescent -and $watch.ElapsedMilliseconds -lt 3000){Start-Sleep -Milliseconds 5}
    Check ($replacement.IsQuiescent -and (Test-Path $r.Marker)) 'cancelled-close browser accepts new thumbnail work'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    $viewer.Close();$watch.Restart()
    while(!$viewer.IsDisposed -and $watch.ElapsedMilliseconds -lt 3500){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 10}
    Check ($viewer.IsDisposed -and $mb.IsQuiescent -and !(Test-Path $leasePath)) 'accepted main-form close completes only after worker drain and releases research lease'

    # Execute the actual measurement failure boundary against a real viewer-owned legacy
    # factory. It must persist FAIL and retain its message loop until factory finally.
    $viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
    $owner=[Windows.Forms.Panel]::new();$viewer.Controls.Add($owner)
    $owned=[DqixThumbnailStore]::new($owner,8,8);$stores.Add($owned)
    $h=Gate 'harness';$h.StartLegacy($owned);Started $h
    Check (!$viewer.ThumbnailWorkIsQuiescent) 'viewer quiescence includes shared non-model thumbnail stores'
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Measure-DqixCandidatePerformance.ps1'),[ref]$tokens,[ref]$errors)
    foreach($name in @('Write-Utf8Json','Diagnostics-Start','Diagnostics-Delta','New-WorkerEvidence','Save-WorkerEvidence','Fail-WorkerEvidence','Wait-WorkerThumbnailShutdown')) {
        $node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true)
        if($null -eq $node){throw "Missing measurement lifecycle helper $name"}
        . ([scriptblock]::Create($node.Extent.Text))
    }
    $evidence=New-WorkerEvidence (Join-Path $run 'shutdown-worker.json') ([ordered]@{Phase='shutdown-quiescence';Status='running'})
    $h.ReleaseAfter(200);$failed=$false
    try { Wait-WorkerThumbnailShutdown $viewer $evidence 30 } catch { $failed=$_.Exception.Message.Contains('Shutdown incomplete') }
    Check ($failed -and $viewer.ThumbnailWorkIsQuiescent -and $h.Cleaned -eq 1 -and !$viewer.IsDisposed) 'measurement timeout stays failed, retains resources, and cannot return until staging finally drains'
    $record=Get-Content $evidence.Path -Raw | ConvertFrom-Json
    Check ($record.Status -eq 'Fail' -and $record.Error.Contains('Shutdown incomplete')) 'measurement deadline failure is persisted, never relabelled a pass'
    $viewer.Dispose()
    $source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Measure-DqixCandidatePerformance.ps1'))
    Check ($source.IndexOf('Wait-WorkerThumbnailShutdown $viewer $evidence') -lt $source.IndexOf('$cacheBytes = Directory-Bytes $cache')) 'successful final cache sampling follows production drain boundary'
    foreach($g in $gates) { Check ($g.TimedOut -eq 0 -and $g.CallbackTimedOut -eq 0 -and $g.Running -eq 0) 'fixture completed without masking a gate timeout' }
    Write-Host "PASS: $script:checks thumbnail shutdown checks; $run"
} finally {
    foreach($g in $gates){[void]$g.Release.Set()}
    foreach($s in $stores){if(!$s.WaitForShutdown(3000)){throw 'Fixture cleanup failed to drain; not a test pass'}}
    if($null -ne $browser){$browser.Dispose()}
    if($null -ne $paintForm){$paintForm.Dispose()}
    if($null -ne $viewer){$viewer.Dispose()}
    foreach($g in $gates){$g.Dispose()}
}
