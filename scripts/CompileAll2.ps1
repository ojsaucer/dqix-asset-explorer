$paired=@('DqixModelResources.cs','DqixResearchStore.cs','DqixTextureCatalog.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixViewerStartup.cs')
$helpers=@('DqixMovieTools.cs','DqixMovieResource.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixBrowserAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixPortableProject.cs','DqixDecompReference.cs','DqixResearchStore.cs','DqixMonsterRelationshipProvider.cs','DqixBrowserShellModel.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWorkflow.cs','DqixAreaScenes.cs','DqixAreaModelManifest.cs','DqixMapGeometryExport.cs','DqixExportRules.cs','DqixPreparationFiles.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixCollision.cs','DqixCollisionView.cs','DqixLzDecompressor.cs')
$helpers += @('DqixDurableJson.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs')
$helpers += @('DqixAllFilesBrowser.cs')
$helpers += @('DqixGameplayData.cs')
$helpers += @('DqixWork.cs')
$helpers += @('DqixArchiveExtraction.cs')
$helpers += @('DqixResourceAccess.cs')
$helpers += @('DqixUniversalInventory.cs','DqixCensusRules.cs')
if (Get-Variable -Name DqixCompileExtras -ErrorAction SilentlyContinue) { $helpers += $DqixCompileExtras }
# The app's desktop project compiles these sources directly. The PowerShell host compiles the same
# files and supplies only the PowerShell-only adapters that the app cannot reference.
$extras=@('src\DqixDesktop\DqixRow.cs','src\DqixDesktop\Shell\DqixShellLayout.cs','src\DqixDesktop\Shell\DqixThemedSplit.cs','src\DqixDesktop\Shell\DqixThemedTabs.cs','src\DqixDesktop\Shell\DqixWindowTheme.cs','src\DqixDesktop\Shell\DqixMenuTheme.cs','src\DqixDesktop\Shell\AllFilesPage.cs','src\DqixDesktop\Shell\AnimationsPage.cs','src\DqixDesktop\Shell\MoviesPage.cs','src\DqixDesktop\Shell\MovieListing.cs','src\DqixDesktop\Workspace\RuntimeLayout.cs','src\DqixDesktop\Workspace\BundledSources.cs','src\DqixDesktop\Workspace\WorkspaceLocator.cs','src\DqixDesktop\Workspace\WorkspaceContract.cs','src\DqixDesktop\Workspace\SourceRepairDialog.cs','src\DqixDesktop\Workspace\WorkspaceRepair.cs','src\DqixDesktop\Workspace\PreparedPaths.cs','src\DqixDesktop\Workspace\PreparedWorkspaceStatus.cs','src\DqixDesktop\Workspace\StartupService.cs','src\DqixDesktop\Workspace\BuildActivation.cs','src\DqixDesktop\Workspace\SectionCheck.cs','src\DqixDesktop\Workspace\CheckpointLocator.cs','src\DqixDesktop\Preparation\PreparationPaths.cs','src\DqixDesktop\Preparation\AtomicFile.cs','tests\host\DqixPowerShellHost.cs','tests\host\DqixRowPowerShell.cs')
$paths=@()
foreach ($name in $helpers) { if ($paired -ccontains $name) { $paths += Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } else { $paths += Join-Path (Split-Path -Parent $PSScriptRoot) $name } }
foreach ($name in $extras) { $paths += Join-Path (Split-Path -Parent $PSScriptRoot) $name }
$referenced=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','PresentationCore','PresentationFramework','WindowsFormsIntegration','WindowsBase','System.Xaml','Accessibility')
# A gate run compiles the same helper sources in many fresh processes. With a cache folder named,
# compile the set once to a DLL and let later suites load that DLL instead of compiling again.
$cacheDirectory=$env:DQIX_COMPILE_CACHE
if (![String]::IsNullOrWhiteSpace($cacheDirectory)) {
    $sha=[Security.Cryptography.SHA256]::Create()
    $fingerprint=New-Object Text.StringBuilder
    foreach ($path in $paths) {
        $full=[IO.Path]::GetFullPath($path)
        [void]$fingerprint.Append($full).Append("`n")
        $bytes=[IO.File]::ReadAllBytes($full)
        [void]$fingerprint.Append([Convert]::ToBase64String($sha.ComputeHash($bytes))).Append("`n")
    }
    foreach ($reference in $referenced) { [void]$fingerprint.Append($reference).Append("`n") }
    $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint.ToString())))).Replace('-','').ToLowerInvariant()
    $sha.Dispose()
    [void][IO.Directory]::CreateDirectory($cacheDirectory)
    $dll=Join-Path $cacheDirectory ('dqix-helpers-' + $key + '.dll')
    $cacheWaitMs = 180000
    if ($env:DQIX_COMPILE_CACHE_WAIT_MS -match '^\d+$') { $cacheWaitMs = [Math]::Min(3600000, [int]$env:DQIX_COMPILE_CACHE_WAIT_MS) }
    if (!(Test-Path -LiteralPath $dll -PathType Leaf)) {
        $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompileCache_' + $key.Substring(0,24)))
        $owned=$false
        try {
            try { $owned=$mutex.WaitOne($cacheWaitMs) } catch [Threading.AbandonedMutexException] { $owned=$true }
            if ($owned -and !(Test-Path -LiteralPath $dll -PathType Leaf)) {
                $temp=Join-Path $cacheDirectory ('dqix-helpers-' + $key + '.' + $PID + '.' + [guid]::NewGuid().ToString('N') + '.tmp.dll')
                try {
                    Add-Type -Path $paths -ReferencedAssemblies $referenced -OutputAssembly $temp -OutputType Library -IgnoreWarnings -ErrorAction Stop
                    try { [IO.File]::Move($temp, $dll) }
                    catch { if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw } }
                } finally {
                    for ($attempt = 0; $attempt -lt 3 -and (Test-Path -LiteralPath $temp); $attempt++) {
                        try { Remove-Item -LiteralPath $temp -Force -ErrorAction Stop } catch { Start-Sleep -Milliseconds 50 }
                    }
                }
            }
        } finally {
            if ($owned) { try { $mutex.ReleaseMutex() } catch { } }
            $mutex.Dispose()
        }
    }
    if (!(Test-Path -LiteralPath $dll -PathType Leaf)) {
        # The lock was not acquired inside the bounded wait. Compile only in memory so this
        # process cannot write a partial or racing cache file; the gate removes its own folder.
        Add-Type -Path $paths -ReferencedAssemblies $referenced -IgnoreWarnings -ErrorAction Stop
        Write-Host 'compile ok'
        return
    }
    foreach ($reference in $referenced) { if (![IO.Path]::IsPathRooted($reference)) { Add-Type -AssemblyName $reference -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
    Write-Host 'compile ok'
    return
}
Add-Type -Path $paths -ReferencedAssemblies $referenced -IgnoreWarnings -ErrorAction Stop
Write-Host 'compile ok'
