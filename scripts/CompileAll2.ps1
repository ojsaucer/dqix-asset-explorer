$paired=@('DqixModelResources.cs','DqixResearchStore.cs','DqixTextureCatalog.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixViewerStartup.cs')
$helpers=@('DqixMovieTools.cs','DqixMovieResource.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixBrowserAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixTextureInspectorModels.cs','DqixTextureInspector.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixModelPreviewSession.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixNestedMemberData.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixPortableProject.cs','DqixDecompReference.cs','DqixResearchStore.cs','DqixMonsterRelationshipProvider.cs','DqixBrowserShellModel.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWorkflow.cs','DqixAreaScenes.cs','DqixAreaModelManifest.cs','DqixMapGeometryExport.cs','DqixExportRules.cs','DqixPreparationFiles.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixCollision.cs','DqixCollisionView.cs','DqixLzDecompressor.cs')
$helpers += @('DqixDurableJson.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs')
$helpers += @('DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixPlayerStage0.cs','DqixPlayerStage0Panel.cs','DqixPlayerStage1.cs','DqixAudioBrowser.cs')
$helpers += @('DqixAllFilesBrowser.cs')
$helpers += @('DqixGameplayData.cs','DqixCovGapExports.cs')
$helpers += @('DqixWork.cs')
$helpers += @('DqixEmptyGeometryLabelCatalog.cs')
$helpers += @('DqixArchiveExtraction.cs')
$helpers += @('DqixResourceAccess.cs')
$helpers += @('DqixUniversalInventory.cs','DqixCensusRules.cs')
$helpers += @('DqixSemanticIndex.cs','DqixMonsterPage.cs','DqixEquipmentItemPage.cs')
if (Get-Variable -Name DqixCompileExtras -ErrorAction SilentlyContinue) { $helpers += $DqixCompileExtras }
# The app's desktop project compiles these sources directly. The PowerShell host compiles the same
# files and supplies only the PowerShell-only adapters that the app cannot reference.
$extras=@('src\DqixDesktop\DqixRow.cs','src\DqixDesktop\Shell\DqixShellLayout.cs','src\DqixDesktop\Shell\DqixThemedSplit.cs','src\DqixDesktop\Shell\DqixThemedTabs.cs','src\DqixDesktop\Shell\DqixWindowTheme.cs','src\DqixDesktop\Shell\DqixMenuTheme.cs','src\DqixDesktop\Shell\AllFilesPage.cs','src\DqixDesktop\Shell\AnimationsPage.cs','src\DqixDesktop\Shell\MoviesPage.cs','src\DqixDesktop\Shell\MovieListing.cs','src\DqixDesktop\Workspace\RuntimeLayout.cs','src\DqixDesktop\Workspace\BundledSources.cs','src\DqixDesktop\Workspace\WorkspaceLocator.cs','src\DqixDesktop\Workspace\WorkspaceContract.cs','src\DqixDesktop\Workspace\SourceRepairDialog.cs','src\DqixDesktop\Workspace\WorkspaceRepair.cs','src\DqixDesktop\Workspace\PreparedPaths.cs','src\DqixDesktop\Workspace\PreparedWorkspaceStatus.cs','src\DqixDesktop\Workspace\StartupService.cs','src\DqixDesktop\Workspace\BuildActivation.cs','src\DqixDesktop\Workspace\SectionCheck.cs','src\DqixDesktop\Workspace\CheckpointLocator.cs','src\DqixDesktop\Preparation\PreparationPaths.cs','src\DqixDesktop\Preparation\AtomicFile.cs','tests\host\DqixPowerShellHost.cs','tests\host\DqixRowPowerShell.cs')
$csSourcePaths = @{
    'DqixAdditiveCohort.cs' = 'src\DqixDesktop\Analysis\DqixAdditiveCohort.cs';
    'DqixAllFilesBrowser.cs' = 'src\DqixDesktop\Shell\DqixAllFilesBrowser.cs';
    'DqixAnimatedExport.cs' = 'src\DqixDesktop\Export\DqixAnimatedExport.cs';
    'DqixArchiveExtraction.cs' = 'src\DqixDesktop\Containers\DqixArchiveExtraction.cs';
    'DqixAreaModelManifest.cs' = 'src\DqixDesktop\Maps\DqixAreaModelManifest.cs';
    'DqixAreaScenes.cs' = 'src\DqixDesktop\Maps\DqixAreaScenes.cs';
    'DqixAssetCapability.cs' = 'src\DqixDesktop\Core\DqixAssetCapability.cs';
    'DqixAssetCapabilityAdapter.cs' = 'src\DqixDesktop\Core\DqixAssetCapabilityAdapter.cs';
    'DqixAssetContainers.cs' = 'src\DqixDesktop\Containers\DqixAssetContainers.cs';
    'DqixAssetCoverage.cs' = 'src\DqixDesktop\Analysis\DqixAssetCoverage.cs';
    'DqixAssetLinks.cs' = 'src\DqixDesktop\Data\DqixAssetLinks.cs';
    'DqixTextureInspectorModels.cs' = 'src\DqixDesktop\Data\DqixTextureInspectorModels.cs';
    'DqixTextureInspector.cs' = 'src\DqixDesktop\Data\DqixTextureInspector.cs';
    'DqixAudioBrowser.cs' = 'src\DqixDesktop\Media\DqixAudioBrowser.cs';
    'DqixAudioInventory.cs' = 'src\DqixDesktop\Media\DqixAudioInventory.cs';
    'DqixBrowserAdapter.cs' = 'src\DqixDesktop\Shell\DqixBrowserAdapter.cs';
    'DqixBrowserShellModel.cs' = 'src\DqixDesktop\Shell\DqixBrowserShellModel.cs';
    'DqixCensusRules.cs' = 'src\DqixDesktop\Data\DqixCensusRules.cs';
    'DqixCitationCheck.cs' = 'src\DqixDesktop\Core\DqixCitationCheck.cs';
    'DqixCollision.cs' = 'src\DqixDesktop\Maps\DqixCollision.cs';
    'DqixCollisionView.cs' = 'src\DqixDesktop\Maps\DqixCollisionView.cs';
    'DqixContactSheet.cs' = 'src\DqixDesktop\Analysis\DqixContactSheet.cs';
    'DqixContextRefinement20261012.cs' = 'src\DqixDesktop\Analysis\DqixContextRefinement20261012.cs';
    'DqixCoverage.cs' = 'src\DqixDesktop\Analysis\DqixCoverage.cs';
    'DqixDatabaseSchema.cs' = 'src\DqixDesktop\Data\DqixDatabaseSchema.cs';
    'DqixDecompReference.cs' = 'src\DqixDesktop\Core\DqixDecompReference.cs';
    'DqixDiagnostics.cs' = 'src\DqixDesktop\Core\DqixDiagnostics.cs';
    'DqixDurableJson.cs' = 'src\DqixDesktop\Core\DqixDurableJson.cs';
    'DqixEquipmentInventoryJson.cs' = 'src\DqixDesktop\Player\DqixEquipmentInventoryJson.cs';
    'DqixEmptyGeometryLabelCatalog.cs' = 'src\DqixDesktop\Models\DqixEmptyGeometryLabelCatalog.cs';
    'DqixEquipmentInventoryModel.cs' = 'src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs';
    'DqixExplicitMeshManifest.cs' = 'src\DqixDesktop\Models\DqixExplicitMeshManifest.cs';
    'DqixExplicitMeshProvider.cs' = 'src\DqixDesktop\Models\DqixExplicitMeshProvider.cs';
    'DqixExportRules.cs' = 'src\DqixDesktop\Export\DqixExportRules.cs';
    'DqixFontMaskExtractor.cs' = 'src\DqixDesktop\Graphics\DqixFontMaskExtractor.cs';
    'DqixFonts.cs' = 'src\DqixDesktop\Graphics\DqixFonts.cs';
    'DqixGameplayData.cs' = 'src\DqixDesktop\Data\DqixGameplayData.cs';
    'DqixGp2Extractor.cs' = 'src\DqixDesktop\Containers\DqixGp2Extractor.cs';
    'DqixGpcVerifier.cs' = 'src\DqixDesktop\Containers\DqixGpcVerifier.cs';
    'DqixGraphics.cs' = 'src\DqixDesktop\Graphics\DqixGraphics.cs';
    'DqixIndexedPlayerMeshProvider.cs' = 'src\DqixDesktop\Player\DqixIndexedPlayerMeshProvider.cs';
    'DqixLzDecompressor.cs' = 'src\DqixDesktop\Containers\DqixLzDecompressor.cs';
    'DqixCovGapExports.cs' = 'src\DqixDesktop\Export\DqixCovGapExports.cs';
    'DqixMapGeometryExport.cs' = 'src\DqixDesktop\Maps\DqixMapGeometryExport.cs';
    'DqixMobiclip.cs' = 'src\DqixDesktop\Media\DqixMobiclip.cs';
    'DqixModelGeometry.cs' = 'src\DqixDesktop\Models\DqixModelGeometry.cs';
    'DqixModelPreviewSession.cs' = 'src\DqixModelSession\DqixModelPreviewSession.cs';
    'DqixModelPreview.cs' = 'src\DqixDesktop\Models\DqixModelPreview.cs';
    'DqixThumbnailScheduler.cs' = 'src\DqixDesktop\Models\DqixThumbnailScheduler.cs';
    'DqixModelRaster.cs' = 'src\DqixDesktop\Models\DqixModelRaster.cs';
    'DqixThumbnailIdentity.cs' = 'src\DqixDesktop\Models\DqixThumbnailIdentity.cs';
    'DqixThumbnailGenerator.cs' = 'src\DqixDesktop\Models\DqixThumbnailGenerator.cs';
    'DqixMonsterNamingPilot.cs' = 'src\DqixDesktop\Models\DqixMonsterNamingPilot.cs';
    'DqixMonsterRelationshipProvider.cs' = 'src\DqixDesktop\Models\DqixMonsterRelationshipProvider.cs';
    'DqixMovieResource.cs' = 'src\DqixDesktop\Media\DqixMovieResource.cs';
    'DqixMovieTools.cs' = 'src\DqixDesktop\Media\DqixMovieTools.cs';
    'DqixNarc.cs' = 'src\DqixDesktop\Containers\DqixNarc.cs';
    'DqixNitroCell.cs' = 'src\DqixDesktop\Graphics\DqixNitroCell.cs';
    'DqixNitroCellView.cs' = 'src\DqixDesktop\Graphics\DqixNitroCellView.cs';
    'DqixOverlayEvidence.cs' = 'src\DqixDesktop\Data\DqixOverlayEvidence.cs';
    'DqixPaletteContexts.cs' = 'src\DqixDesktop\Graphics\DqixPaletteContexts.cs';
    'DqixPlayerAnimationCapture.cs' = 'src\DqixDesktop\Player\DqixPlayerAnimationCapture.cs';
    'DqixPlayerAnimationSampler.cs' = 'src\DqixDesktop\Player\DqixPlayerAnimationSampler.cs';
    'DqixPlayerAssemblyEvidence.cs' = 'src\DqixDesktop\Player\DqixPlayerAssemblyEvidence.cs';
    'DqixPlayerCompatibilityReport.cs' = 'src\DqixDesktop\Player\DqixPlayerCompatibilityReport.cs';
    'DqixPlayerModelContextResolver.cs' = 'src\DqixDesktop\Player\DqixPlayerModelContextResolver.cs';
    'DqixPlayerPreview.cs' = 'src\DqixDesktop\Player\DqixPlayerPreview.cs';
    'DqixPlayerPreviewBrowser.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewBrowser.cs';
    'DqixPlayerPreviewMeshProvider.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewMeshProvider.cs';
    'DqixPlayerPreviewRenderAdapter.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewRenderAdapter.cs';
    'DqixPlayerPreviewSession.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewSession.cs';
    'DqixPlayerStage0.cs' = 'src\DqixDesktop\Player\DqixPlayerStage0.cs';
    'DqixPlayerStage0Panel.cs' = 'src\DqixDesktop\Player\DqixPlayerStage0Panel.cs';
    'DqixPlayerStage1.cs' = 'src\DqixDesktop\Player\DqixPlayerStage1.cs';
    'DqixPortableProject.cs' = 'src\DqixDesktop\Core\DqixPortableProject.cs';
    'DqixPreparationCache.cs' = 'src\DqixDesktop\Preparation\DqixPreparationCache.cs';
    'DqixPreparationFiles.cs' = 'src\DqixDesktop\Preparation\DqixPreparationFiles.cs';
    'DqixPreviewExport.cs' = 'src\DqixDesktop\Export\DqixPreviewExport.cs';
    'DqixPreviewTiming.cs' = 'src\DqixDesktop\Export\DqixPreviewTiming.cs';
    'DqixRawMaterialContext.cs' = 'src\DqixDesktop\Graphics\DqixRawMaterialContext.cs';
    'DqixResearchPanel.cs' = 'src\DqixDesktop\Research\DqixResearchPanel.cs';
    'DqixResearchSession.cs' = 'src\DqixDesktop\Research\DqixResearchSession.cs';
    'DqixResearchWindow.cs' = 'src\DqixDesktop\Research\DqixResearchWindow.cs';
    'DqixResearchWorkflow.cs' = 'src\DqixDesktop\Research\DqixResearchWorkflow.cs';
    'DqixResourceAccess.cs' = 'src\DqixDesktop\Core\DqixResourceAccess.cs';
    'DqixRomImport.cs' = 'src\DqixDesktop\Containers\DqixRomImport.cs';
    'DqixNestedMemberData.cs' = 'src\DqixDesktop\Containers\DqixNestedMemberData.cs';
    'DqixRomSymbolExtractor.cs' = 'src\DqixDesktop\Symbols\DqixRomSymbolExtractor.cs';
    'DqixRuntimeResourceRoles.cs' = 'src\DqixDesktop\Data\DqixRuntimeResourceRoles.cs';
    'DqixSavedSelections.cs' = 'src\DqixDesktop\Shell\DqixSavedSelections.cs';
    'DqixScriptStrings.cs' = 'src\DqixDesktop\Data\DqixScriptStrings.cs';
    'DqixSpritePreview.cs' = 'src\DqixDesktop\Graphics\DqixSpritePreview.cs';
    'DqixSymbolNativeAudit.cs' = 'src\DqixDesktop\Analysis\DqixSymbolNativeAudit.cs';
    'DqixSymbols.cs' = 'src\DqixDesktop\Symbols\DqixSymbols.cs';
    'DqixTextureEvidence.cs' = 'src\DqixDesktop\Graphics\DqixTextureEvidence.cs';
    'DqixTextureGapAnalysis.cs' = 'src\DqixDesktop\Analysis\DqixTextureGapAnalysis.cs';
    'DqixTextureRoundTrip.cs' = 'src\DqixDesktop\Analysis\DqixTextureRoundTrip.cs';
    'DqixUniversalInventory.cs' = 'src\DqixDesktop\Data\DqixUniversalInventory.cs';
    'DqixWork.cs' = 'src\DqixDesktop\Core\DqixWork.cs';
    'Test-DqixMonsterSweepChecks.cs' = 'src\DqixDesktop\Tests\Test-DqixMonsterSweepChecks.cs';
    'Test-DqixNativeGeometryEvidence.cs' = 'src\DqixDesktop\Tests\Test-DqixNativeGeometryEvidence.cs';
    'Test-DqixQuadEvidence.cs' = 'src\DqixDesktop\Tests\Test-DqixQuadEvidence.cs';
    'DqixModelResources.cs' = 'src\DqixDesktop\DqixModelResources.cs';
    'DqixThumbnailMasterStore.cs' = 'src\DqixDesktop\Models\DqixThumbnailMasterStore.cs';
    'DqixThumbnailCache.cs' = 'src\DqixDesktop\Models\DqixThumbnailCache.cs';
    'DqixResearchStore.cs' = 'src\DqixDesktop\DqixResearchStore.cs';
    'DqixTextureCatalog.cs' = 'src\DqixDesktop\DqixTextureCatalog.cs';
    'DqixTextureExport.cs' = 'src\DqixDesktop\DqixTextureExport.cs';
    'DqixTextureViewer.cs' = 'src\DqixDesktop\DqixTextureViewer.cs';
    'DqixSemanticIndex.cs' = 'src\DqixDesktop\Data\DqixSemanticIndex.cs';
    'DqixMonsterPage.cs' = 'src\DqixDesktop\Shell\DqixMonsterPage.cs';
    'DqixEquipmentItemPage.cs' = 'src\DqixDesktop\Shell\DqixEquipmentItemPage.cs';
    'DqixViewerStartup.cs' = 'src\DqixDesktop\DqixViewerStartup.cs';
}
$paths=@()
foreach ($name in $helpers) { if ($csSourcePaths.ContainsKey($name)) { $paths += Join-Path (Split-Path -Parent $PSScriptRoot) $csSourcePaths[$name] } else { $paths += Join-Path (Split-Path -Parent $PSScriptRoot) $name } }
foreach ($name in $extras) { $paths += Join-Path (Split-Path -Parent $PSScriptRoot) $name }
$paths += @('src\DqixRendering\RenderContract.cs','src\DqixRendering\RenderSceneBinary.cs','src\DqixRendering.OpenGL\Gl.cs','src\DqixRendering.OpenGL\WglContext.cs','src\DqixRendering.OpenGL\EglContext.cs','src\DqixRendering.OpenGL\OpenGLRenderBackend.cs') | ForEach-Object { Join-Path (Split-Path -Parent $PSScriptRoot) $_ }
$referenced=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','PresentationCore','PresentationFramework','WindowsFormsIntegration','WindowsBase','System.Xaml','Accessibility','System.Numerics')
# A gate run compiles the same helper sources in many fresh processes. Compile the set once to an
# on-disk DLL and let later suites load that DLL instead of compiling again. Without
# DQIX_COMPILE_CACHE, use the user LocalApplicationData Temp folder (suites redirect TEMP into
# their run folder while they compile), so the loaded assembly always has a file path (some
# suites reference Assembly.Location) with or without the variable.
$cacheDirectory=$env:DQIX_COMPILE_CACHE
if ([String]::IsNullOrWhiteSpace($cacheDirectory)) {
    $localAppData=[Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    if ([String]::IsNullOrWhiteSpace($localAppData)) { $localAppData=[IO.Path]::GetTempPath() }
    $cacheDirectory=Join-Path $localAppData 'Temp\dqix-compile-cache'
}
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
        # The lock was not acquired inside the bounded wait. Compile to a private file so this
        # process cannot write a partial or racing shared cache file and the loaded assembly
        # still has a file path.
        $privateDll=Join-Path $cacheDirectory ('dqix-helpers-' + $key + '.' + $PID + '.' + [guid]::NewGuid().ToString('N') + '.dll')
        Add-Type -Path $paths -ReferencedAssemblies $referenced -OutputAssembly $privateDll -OutputType Library -IgnoreWarnings -ErrorAction Stop
        foreach ($reference in $referenced) { if (![IO.Path]::IsPathRooted($reference)) { Add-Type -AssemblyName $reference -ErrorAction SilentlyContinue } }
        Add-Type -Path $privateDll -ErrorAction Stop
        Write-Host 'compile ok'
        return
    }
    foreach ($reference in $referenced) { if (![IO.Path]::IsPathRooted($reference)) { Add-Type -AssemblyName $reference -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
    Write-Host 'compile ok'
    return
}
