[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run in a fresh powershell.exe -NoProfile -STA process.' }
if ('DqixThumbnailStore' -as [type]) { throw 'Fresh process required: compile current helpers, not previously loaded types.' }
# PRE-FIX diagnostic retained for historical reproduction, not a post-fix acceptance test.
# Its noncancellable gated browser.Dispose now deliberately reports incomplete shutdown.
# Use Test-DqixThumbnailShutdown.ps1 for the passing cancellation/drain regression.
# Exit 1 / an incomplete-shutdown error here is not a passing regression.
# Only a fresh, task-owned synthetic directory is used; no ROM/checkpoint/model load or existing cache access.
$run = Join-Path $env:LOCALAPPDATA ('Temp\opencode\thumbnail-shutdown-probe-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
# Synthetic compile list from Test-DqixModelAutoLoad.ps1:8-10,19-20 (not its native smoke branch).
$helpers = @('DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixAllFilesBrowser.cs','DqixWork.cs','DqixArchiveExtraction.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixMovieTools.cs','DqixMobiclip.cs','DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixCollision.cs','DqixCollisionView.cs','DqixResearchWindow.cs','DqixGameplayData.cs')
$wpf = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
$refs = @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$assembly = Join-Path $run 'current-helpers.dll'
. "$PSScriptRoot\DqixHostCompile.ps1"
Add-DqixHostAppTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($helpers | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) }) }) -References $refs -OutputAssembly $assembly
Add-Type -Path $assembly
Add-Type -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core',$assembly) -TypeDefinition @'
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Diagnostics;
public sealed class ThumbnailShutdownGate : IDisposable {
    public readonly ManualResetEvent Started = new ManualResetEvent(false);
    public readonly ManualResetEvent Release = new ManualResetEvent(false);
    public readonly ManualResetEvent Finished = new ManualResetEvent(false);
    public int Running, QueuedRan, TimedOut;
    public string Marker;
    public Bitmap Factory() {
        Interlocked.Exchange(ref Running, 1); Started.Set();
        try {
            if (!Release.WaitOne(8000)) { Interlocked.Exchange(ref TimedOut, 1); return null; }
            File.WriteAllText(Marker, "synthetic factory continued after caller shutdown observation");
            return new Bitmap(2, 2);
        } finally { Interlocked.Exchange(ref Running, 0); Finished.Set(); }
    }
    public Bitmap QueuedFactory() { Interlocked.Increment(ref QueuedRan); return new Bitmap(2, 2); }
    public void RequestActive(DqixThumbnailStore store, string key) { store.Request(key, Factory); }
    public void RequestQueued(DqixThumbnailStore store, string key) { store.Request(key, QueuedFactory); }
    public static object Field(object obj, string name) {
        return obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
    }
    public static bool Drain(DqixThumbnailStore store) {
        Stopwatch clock = Stopwatch.StartNew();
        do {
            lock (Field(store, "gate")) { if ((int)Field(store, "active") == 0) return true; }
            Thread.Sleep(5);
        } while (clock.ElapsedMilliseconds < 10000);
        return false;
    }
    public static bool BoundedDispose(DqixThumbnailStore store) {
        Thread thread = new Thread(delegate() { store.Dispose(); }); thread.IsBackground = true;
        thread.Start(); return thread.Join(1000);
    }
    public void Dispose() { Started.Dispose(); Release.Dispose(); Finished.Dispose(); }
}
'@
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$observations = [ordered]@{ SyntheticDirectory=$run; ExpectedLifecycle='Shutdown cancels or drains active thumbnail factories before final cache snapshot/process exit; browser releases owned stores and bitmap memory.' }
$store = $null; $browser = $null; $list = $null; $grid = $null; $cache = $null
$gates = [Collections.Generic.List[object]]::new()
$stores = [Collections.Generic.List[object]]::new()
$cleanupComplete = $true
try {
    $store = [DqixThumbnailStore]::new($null, 8, 8); $stores.Add($store)
    $gate = [ThumbnailShutdownGate]::new(); $gates.Add($gate); $gate.Marker = Join-Path $run 'standalone-after-dispose.txt'
    $gate.RequestActive($store, 'active')
    if (!$gate.Started.WaitOne(3000)) { throw 'Factory did not start within bound.' }
    $gate.RequestQueued($store, 'queued')
    $store.ClearQueued()
    $observations.ClearQueuedLeavesFactoryRunning = ($gate.Running -eq 1 -and $store.QueuedCount -eq 0)
    $observations.DisposeReturnedBeforeRelease = [ThumbnailShutdownGate]::BoundedDispose($store)
    $observations.FactoryRunningAfterDisposeReturned = ($gate.Running -eq 1)
    $observations.PendingFalseDespiteActiveFactory = !$store.IsPending('active')
    $observations.PublicLifecycleMethods = @([DqixThumbnailStore].GetMethods() | Where-Object { $_.DeclaringType -eq [DqixThumbnailStore] } | ForEach-Object { $_.ToString() })
    $gate.Release.Set() | Out-Null
    if (![ThumbnailShutdownGate]::Drain($store)) { throw 'Standalone pump failed bounded drain.' }
    $observations.SyntheticWriteAfterDispose = [IO.File]::Exists($gate.Marker)
    $observations.ClearedQueuedFactoryRan = $gate.QueuedRan

    $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(), [Management.Automation.PSObject[]]@(), $run, [string[]]@())
    $options = [DqixModelOptions]::new(); $options.Workspace = $run; $options.CacheDirectory = Join-Path $run 'synthetic-model-cache'
    $placeholderTool = Join-Path $run 'apicula.exe'; [IO.File]::WriteAllText($placeholderTool, 'placeholder'); $options.ConverterPath = $placeholderTool
    foreach ($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) {
        $options.HelperHashes.Add($name, (Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }))).Hash)
    }
    $browser = [DqixModelBrowser]::new($library, $options)
    $browser.SetGridLayout($true) # Exercises actual grid-store creation with no model index.
    $list = [ThumbnailShutdownGate]::Field($browser, 'listThumbs')
    $grid = [ThumbnailShutdownGate]::Field($browser, 'gridThumbs')
    $cache = [ThumbnailShutdownGate]::Field($browser, 'thumbCache')
    if ($null -eq $list -or $null -eq $grid -or $null -eq $cache) { throw 'Browser fixture did not initialize owned thumbnail objects.' }
    $cache.PutMemory('synthetic-retained-bitmap', [Drawing.Bitmap]::new(2,2))
    foreach ($pair in @(@('list',$list), @('grid',$grid))) {
        $stores.Add($pair[1]); $g = [ThumbnailShutdownGate]::new(); $gates.Add($g)
        $g.Marker = Join-Path $run ($pair[0] + '-after-browser-dispose.txt')
        $g.RequestActive($pair[1], 'synthetic-active')
        if (!$g.Started.WaitOne(3000)) { throw 'Browser-store factory did not start within bound.' }
    }
    $observations.BrowserActiveWorkersWithTwoThumbnailFactories = $browser.ActiveWorkers
    $browser.Dispose()
    $observations.BrowserIsDisposed = $browser.IsDisposed
    $observations.ListStoreDisposedByBrowser = [ThumbnailShutdownGate]::Field($list,'disposed')
    $observations.GridStoreDisposedByBrowser = [ThumbnailShutdownGate]::Field($grid,'disposed')
    $observations.BrowserFactoriesStillRunning = @($gates | Select-Object -Skip 1 | Where-Object { $_.Running -eq 1 }).Count
    $observations.ThumbnailMemoryRetainedAfterBrowserDispose = ($null -ne $cache.GetMemory('synthetic-retained-bitmap'))
    foreach ($g in $gates) { $g.Release.Set() | Out-Null }
    foreach ($s in $stores) { if (![ThumbnailShutdownGate]::Drain($s)) { throw 'Browser-store pump failed bounded drain.' } }
    $observations.BrowserFactoriesWroteAfterBrowserDispose = ([IO.File]::Exists($gates[1].Marker) -and [IO.File]::Exists($gates[2].Marker))
    $observations.Status = if ($observations.FactoryRunningAfterDisposeReturned -or !$observations.ListStoreDisposedByBrowser -or !$observations.GridStoreDisposedByBrowser -or $observations.ThumbnailMemoryRetainedAfterBrowserDispose) { 'FAIL: expected shutdown lifecycle not satisfied (reproduced; no repair implemented)' } else { 'No lifecycle failure reproduced; review observations, not a repair certification' }
}
finally {
    foreach ($g in $gates) { $g.Release.Set() | Out-Null }
    if ($null -ne $browser) { $browser.Dispose() }
    foreach ($s in $stores) {
        $s.Dispose()
        if (![ThumbnailShutdownGate]::Drain($s)) { $cleanupComplete = $false }
    }
    if ($null -ne $cache) { $cache.ClearMemory() }
    foreach ($g in $gates) {
        if ($g.Running -ne 0 -or $g.TimedOut -ne 0) { $cleanupComplete = $false }
        if ($g.Running -eq 0) { $g.Dispose() }
    }
    $observations.CleanupDrainedAllPumpsWithoutFactoryTimeout = $cleanupComplete
    $observations | ConvertTo-Json -Depth 5
}
if (!$cleanupComplete) { throw 'Probe cleanup/infrastructure failed; do not interpret as lifecycle certification.' }
if ($observations.Status.StartsWith('FAIL:')) { exit 1 }
