<# .SYNOPSIS
Headless test for off-UI-thread disposal of the texture viewer with loaded thumbnails.

.DESCRIPTION
Builds the real DqixTextureViewer off-screen on the owning STA UI thread, attaches a
DqixTileGallery with a loaded thumbnail bitmap borrowed from a DqixThumbnailStore, then
disposes the viewer from a different thread while the owning UI thread pumps messages.
Disposal must detach thumbnail images on the owning UI thread and finish without the
"Detach thumbnail images on the owning UI thread." exception. A direct off-thread call
to DqixTileGallery.DetachImages must still be refused by the UI-thread guard.

Run with Windows PowerShell 5.1 -STA:
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Test-DqixViewerOffThreadDispose.ps1
#>
[CmdletBinding()]
param(
    [string]$Root,
    [string]$TestRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Fresh Windows PowerShell 5.1 STA process required.' }
if (!$Root) { $Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-agent1-offthread-dispose-' + [guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
Write-Host "Evidence: $run"

$helpers = @('DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixAllFilesBrowser.cs','DqixWork.cs','DqixArchiveExtraction.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixMovieTools.cs','DqixMobiclip.cs','DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixCollision.cs','DqixCollisionView.cs','DqixResearchWindow.cs','DqixGameplayData.cs')

$sourceIndex = @{}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root 'src\DqixDesktop') -Recurse -File -Filter '*.cs') {
    if ($file.FullName -notmatch '[\\/](bin|obj)[\\/]') {
        if (!$sourceIndex.ContainsKey($file.Name)) { $sourceIndex[$file.Name] = $file.FullName }
    }
}
$helperPaths = @($helpers | ForEach-Object {
    if (!$sourceIndex.ContainsKey($_)) { throw "Missing source helper: $_" }
    $sourceIndex[$_]
})
$wpf = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
$refs = @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',(Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$assembly = Join-Path $run 'helpers.dll'
. (Join-Path $Root 'scripts\DqixHostCompile.ps1')
Add-DqixHostAppTypes -Root $Root -Paths $helperPaths -References $refs -OutputAssembly $assembly
Add-Type -Path $assembly
Add-Type -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core',$assembly) -TypeDefinition @'
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
public sealed class OffThreadViewerFixture {
    public Exception Error;
    private readonly ManualResetEvent done = new ManualResetEvent(false);
    public void RunOnBackground(Action action) {
        done.Reset(); Error = null;
        Thread worker = new Thread(delegate() {
            try { action(); } catch (Exception e) { Error = e; } finally { done.Set(); }
        });
        worker.IsBackground = true; worker.Start();
    }
    public bool Wait(int milliseconds) { return done.WaitOne(milliseconds); }
    public static Action Detach(object root) { return delegate { DqixTileGallery.DetachImages((Control)root); }; }
    public static Action Dispose(object target) { return delegate { ((IDisposable)target).Dispose(); }; }
    public static void Seed(DqixThumbnailStore store) { store.Request("seed", delegate { return new Bitmap(4,4); }); }
}
'@

$checks = 0
function Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw ('FAIL: ' + $Message) }
    $script:checks++
    Write-Host ('PASS: ' + $Message)
}
function PumpUntil($caller, [int]$TimeoutMilliseconds) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $caller.Wait(0) -and $clock.ElapsedMilliseconds -lt $TimeoutMilliseconds) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 5
    }
    return $caller.Wait(0)
}
function Wait-StoreIdle($store) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $store.IsQuiescent -and $clock.ElapsedMilliseconds -lt 3000) { Start-Sleep -Milliseconds 5 }
    if (-not $store.IsQuiescent) { throw 'Thumbnail seed failed to drain within 3 seconds.' }
}

$libraryRoot = Join-Path $run 'library'
[void][IO.Directory]::CreateDirectory($libraryRoot)
$library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(), [Management.Automation.PSObject[]]@(), $libraryRoot, [string[]]@())
$viewer = $null
$viewerOnThread = $null
$stores = [Collections.Generic.List[object]]::new()
$caller = [OffThreadViewerFixture]::new()
try {
    # Off-screen viewer built on the owning STA UI thread.
    $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
    $viewer.SuppressErrorDialogs = $true
    $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $viewer.Location = [Drawing.Point]::new(-20000, -20000)
    $viewer.ShowInTaskbar = $false
    $viewer.Show()
    [Windows.Forms.Application]::DoEvents()
    Check ($viewer.Visible -and -not $viewer.IsDisposed) 'texture viewer is built and shown off-screen on the owning UI thread'

    $gallery = [DqixTileGallery]::new()
    $gallery.Name = 'OffThreadTiles'
    $viewer.Controls.Add($gallery)
    $store = [DqixThumbnailStore]::new($gallery, 8, 8)
    $stores.Add($store)
    [OffThreadViewerFixture]::Seed($store)
    Wait-StoreIdle $store
    $tile = [DqixTileItem]::new()
    $tile.Title = 'Loaded thumbnail'
    $tile.Image = $store.Get('seed')
    $gallery.Items.Add($tile)
    $gallery.Finish()
    Check ($null -ne $tile.Image) 'gallery holds a loaded thumbnail bitmap before disposal'

    # The guard must remain a real check of the UI-thread rule.
    $caller.RunOnBackground([OffThreadViewerFixture]::Detach($viewer))
    $detachDone = PumpUntil $caller 3000
    Check ($detachDone -and $caller.Error -is [InvalidOperationException] -and $caller.Error.Message -eq 'Detach thumbnail images on the owning UI thread.') 'direct off-thread DetachImages is refused by the UI-thread guard'
    Check ($null -ne $tile.Image) 'refused off-thread DetachImages leaves the thumbnail attached'

    # Dispose the off-screen viewer from a thread that does not own its UI handle.
    $caller.RunOnBackground([OffThreadViewerFixture]::Dispose($viewer))
    $disposeDone = PumpUntil $caller 5000
    $errorText = if ($null -eq $caller.Error) { '' } else { $caller.Error.ToString() }
    Check ($disposeDone) 'off-thread disposal finished while the owning UI thread pumped messages'
    Check ($null -eq $caller.Error) ('off-thread disposal raised no thread-affinity error; observed: ' + $errorText)
    Check ($viewer.IsDisposed -and $null -eq $tile.Image) 'disposed viewer detached the loaded thumbnail on the owning UI thread'
    Check ($null -eq $store.Get('seed')) 'thumbnail store released its borrowed bitmap after disposal'
    $viewer = $null

    # Positive control: on-thread detachment and disposal still work.
    $viewerOnThread = [DqixTextureViewer]::new($library, (Join-Path $run 'selections-onthread'))
    $viewerOnThread.SuppressErrorDialogs = $true
    $viewerOnThread.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $viewerOnThread.Location = [Drawing.Point]::new(-20000, -20000)
    $viewerOnThread.ShowInTaskbar = $false
    $viewerOnThread.Show()
    [Windows.Forms.Application]::DoEvents()
    $gallery2 = [DqixTileGallery]::new()
    $gallery2.Name = 'OnThreadTiles'
    $viewerOnThread.Controls.Add($gallery2)
    $store2 = [DqixThumbnailStore]::new($gallery2, 8, 8)
    $stores.Add($store2)
    [OffThreadViewerFixture]::Seed($store2)
    Wait-StoreIdle $store2
    $tile2 = [DqixTileItem]::new()
    $tile2.Title = 'On-thread thumbnail'
    $tile2.Image = $store2.Get('seed')
    $gallery2.Items.Add($tile2)
    [DqixTileGallery]::DetachImages($viewerOnThread)
    Check ($null -eq $tile2.Image) 'on-thread DetachImages still detaches gallery images'
    $viewerOnThread.Dispose()
    Check ($viewerOnThread.IsDisposed -and $null -eq $store2.Get('seed')) 'on-thread viewer disposal completes and releases the store'
    $viewerOnThread = $null

    Write-Host "PASS: $script:checks off-thread viewer disposal checks; $run"
} finally {
    foreach ($s in $stores) { [void]$s.WaitForShutdown(3000) }
    if ($null -ne $viewer) { $viewer.Dispose() }
    if ($null -ne $viewerOnThread) { $viewerOnThread.Dispose() }
}
