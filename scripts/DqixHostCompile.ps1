# Paths and compilers that let a PowerShell test compile the desktop project's single-source helpers.
function Get-DqixHostCoreSources {
    param([Parameter(Mandatory = $true)][string]$Root)
    return @('src\DqixDesktop\DqixRow.cs','tests\host\DqixPowerShellHost.cs','tests\host\DqixRowPowerShell.cs') | ForEach-Object { Join-Path $Root $_ }
}

function Get-DqixHostAppSources {
    param([Parameter(Mandatory = $true)][string]$Root)
    $extras = @(
        'src\DqixDesktop\Shell\DqixShellLayout.cs','src\DqixDesktop\Shell\DqixThemedSplit.cs','src\DqixDesktop\Shell\DqixThemedTabs.cs',
        'src\DqixDesktop\Shell\DqixWindowTheme.cs','src\DqixDesktop\Shell\DqixMenuTheme.cs','src\DqixDesktop\Shell\AllFilesPage.cs',
        'src\DqixDesktop\Shell\AnimationsPage.cs','src\DqixDesktop\Shell\MovieListing.cs','src\DqixDesktop\Shell\MoviesPage.cs',
        'src\DqixDesktop\Workspace\RuntimeLayout.cs','src\DqixDesktop\Workspace\BundledSources.cs','src\DqixDesktop\Workspace\WorkspaceLocator.cs',
        'src\DqixDesktop\Workspace\WorkspaceContract.cs','src\DqixDesktop\Workspace\SourceRepairDialog.cs','src\DqixDesktop\Workspace\WorkspaceRepair.cs',
        'src\DqixDesktop\Workspace\PreparedPaths.cs','src\DqixDesktop\Workspace\PreparedWorkspaceStatus.cs','src\DqixDesktop\Workspace\StartupService.cs',
        'src\DqixDesktop\Workspace\BuildActivation.cs','src\DqixDesktop\Workspace\SectionCheck.cs','src\DqixDesktop\Workspace\CheckpointLocator.cs',
        'src\DqixDesktop\Preparation\PreparationPaths.cs','src\DqixDesktop\Preparation\AtomicFile.cs'
    )
    return (Get-DqixHostCoreSources $Root) + @($extras | ForEach-Object { Join-Path $Root $_ })
}

function Add-DqixHostCoreTypes {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string[]]$Paths,
        [string[]]$References = @(),
        [string]$OutputAssembly = ''
    )
    $refs = @('System.Drawing','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml',[Management.Automation.PSObject].Assembly.Location) + @($References)
    $all = @($Paths) + @(Get-DqixHostCoreSources $Root)
    if ($OutputAssembly) {
        Add-Type -Path $all -ReferencedAssemblies $refs -OutputAssembly $OutputAssembly -OutputType Library -IgnoreWarnings -ErrorAction Stop
    } else {
        Add-Type -Path $all -ReferencedAssemblies $refs -IgnoreWarnings -ErrorAction Stop
    }
}

function Add-DqixHostAppTypes {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string[]]$Paths,
        [string[]]$References = @(),
        [string]$OutputAssembly = ''
    )
    $framework = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    $wpf = Join-Path $framework 'WPF'
    $refs = @('System.Drawing','System.Windows.Forms','System.Core','System.Numerics','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml','Accessibility',[Management.Automation.PSObject].Assembly.Location,
        (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll')) + @($References)
    $refs = @($refs | Select-Object -Unique)
    $rootNames = @('DqixRenderContract.cs','DqixRenderSceneBinary.cs','DqixRenderGl.cs','DqixRenderWgl.cs','DqixRenderEgl.cs','DqixRenderOpenGL.cs','DqixMovieTools.cs','DqixMovieResource.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixSpritePreview.cs','DqixBrowserAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelPreview.cs','DqixEmptyGeometryLabelCatalog.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixNestedMemberData.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixPortableProject.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixBrowserShellModel.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixPlayerStage0.cs','DqixPlayerStage0Panel.cs','DqixPlayerStage1.cs','DqixAudioBrowser.cs','DqixAllFilesBrowser.cs','DqixGameplayData.cs','DqixWork.cs','DqixArchiveExtraction.cs','DqixResourceAccess.cs','DqixUniversalInventory.cs','DqixCensusRules.cs','DqixDurableJson.cs','DqixAreaScenes.cs','DqixAreaModelManifest.cs','DqixMapGeometryExport.cs','DqixExportRules.cs','DqixPreparationFiles.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixCollision.cs','DqixCollisionView.cs','DqixLzDecompressor.cs','DqixCovGapExports.cs','DqixSemanticIndex.cs','DqixMonsterPage.cs','DqixEquipmentItemPage.cs','DqixModelPreviewSession.cs')
    $all = @($Paths) + @(Get-DqixHostCoreSources $Root)
    $needsShell = @($Paths | Where-Object { $_ -match 'DqixTextureViewer\.cs$' }).Count -gt 0
    if ($needsShell) { $all += @(Get-DqixHostAppSources $Root) }
    $moved = @{
        'DqixAdditiveCohort.cs' = 'src\DqixDesktop\Analysis\DqixAdditiveCohort.cs'
        'DqixAllFilesBrowser.cs' = 'src\DqixDesktop\Shell\DqixAllFilesBrowser.cs'
        'DqixAnimatedExport.cs' = 'src\DqixDesktop\Export\DqixAnimatedExport.cs'
        'DqixArchiveExtraction.cs' = 'src\DqixDesktop\Containers\DqixArchiveExtraction.cs'
        'DqixAreaModelManifest.cs' = 'src\DqixDesktop\Maps\DqixAreaModelManifest.cs'
        'DqixAreaScenes.cs' = 'src\DqixDesktop\Maps\DqixAreaScenes.cs'
        'DqixAssetCapability.cs' = 'src\DqixDesktop\Core\DqixAssetCapability.cs'
        'DqixAssetCapabilityAdapter.cs' = 'src\DqixDesktop\Core\DqixAssetCapabilityAdapter.cs'
        'DqixAssetContainers.cs' = 'src\DqixDesktop\Containers\DqixAssetContainers.cs'
        'DqixAssetCoverage.cs' = 'src\DqixDesktop\Analysis\DqixAssetCoverage.cs'
        'DqixAssetLinks.cs' = 'src\DqixDesktop\Data\DqixAssetLinks.cs'
        'DqixAudioBrowser.cs' = 'src\DqixDesktop\Media\DqixAudioBrowser.cs'
        'DqixAudioInventory.cs' = 'src\DqixDesktop\Media\DqixAudioInventory.cs'
        'DqixBrowserAdapter.cs' = 'src\DqixDesktop\Shell\DqixBrowserAdapter.cs'
        'DqixBrowserShellModel.cs' = 'src\DqixDesktop\Shell\DqixBrowserShellModel.cs'
        'DqixCensusRules.cs' = 'src\DqixDesktop\Data\DqixCensusRules.cs'
        'DqixCitationCheck.cs' = 'src\DqixDesktop\Core\DqixCitationCheck.cs'
        'DqixCollision.cs' = 'src\DqixDesktop\Maps\DqixCollision.cs'
        'DqixCollisionView.cs' = 'src\DqixDesktop\Maps\DqixCollisionView.cs'
        'DqixContactSheet.cs' = 'src\DqixDesktop\Analysis\DqixContactSheet.cs'
        'DqixContextRefinement20261012.cs' = 'src\DqixDesktop\Analysis\DqixContextRefinement20261012.cs'
        'DqixCoverage.cs' = 'src\DqixDesktop\Analysis\DqixCoverage.cs'
        'DqixDatabaseSchema.cs' = 'src\DqixDesktop\Data\DqixDatabaseSchema.cs'
        'DqixDecompReference.cs' = 'src\DqixDesktop\Core\DqixDecompReference.cs'
        'DqixDiagnostics.cs' = 'src\DqixDesktop\Core\DqixDiagnostics.cs'
        'DqixDurableJson.cs' = 'src\DqixDesktop\Core\DqixDurableJson.cs'
        'DqixEquipmentInventoryJson.cs' = 'src\DqixDesktop\Player\DqixEquipmentInventoryJson.cs'
        'DqixEquipmentInventoryModel.cs' = 'src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs'
        'DqixExplicitMeshManifest.cs' = 'src\DqixDesktop\Models\DqixExplicitMeshManifest.cs'
        'DqixExplicitMeshProvider.cs' = 'src\DqixDesktop\Models\DqixExplicitMeshProvider.cs'
        'DqixExportRules.cs' = 'src\DqixDesktop\Export\DqixExportRules.cs'
        'DqixFontMaskExtractor.cs' = 'src\DqixDesktop\Graphics\DqixFontMaskExtractor.cs'
        'DqixFonts.cs' = 'src\DqixDesktop\Graphics\DqixFonts.cs'
        'DqixGameplayData.cs' = 'src\DqixDesktop\Data\DqixGameplayData.cs'
        'DqixGp2Extractor.cs' = 'src\DqixDesktop\Containers\DqixGp2Extractor.cs'
        'DqixGpcVerifier.cs' = 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'
        'DqixGraphics.cs' = 'src\DqixDesktop\Graphics\DqixGraphics.cs'
        'DqixIndexedPlayerMeshProvider.cs' = 'src\DqixDesktop\Player\DqixIndexedPlayerMeshProvider.cs'
        'DqixLzDecompressor.cs' = 'src\DqixDesktop\Containers\DqixLzDecompressor.cs'
        'DqixCovGapExports.cs' = 'src\DqixDesktop\Export\DqixCovGapExports.cs'
        'DqixMapGeometryExport.cs' = 'src\DqixDesktop\Maps\DqixMapGeometryExport.cs'
        'DqixMobiclip.cs' = 'src\DqixDesktop\Media\DqixMobiclip.cs'
        'DqixModelGeometry.cs' = 'src\DqixDesktop\Models\DqixModelGeometry.cs'
        'DqixModelPreviewSession.cs' = 'src\DqixModelSession\DqixModelPreviewSession.cs'
        'DqixModelPreview.cs' = 'src\DqixDesktop\Models\DqixModelPreview.cs'
        'DqixEmptyGeometryLabelCatalog.cs' = 'src\DqixDesktop\Models\DqixEmptyGeometryLabelCatalog.cs'
    'DqixThumbnailMasterStore.cs' = 'src\DqixDesktop\Models\DqixThumbnailMasterStore.cs'
    'DqixThumbnailCache.cs' = 'src\DqixDesktop\Models\DqixThumbnailCache.cs'
    'DqixThumbnailScheduler.cs' = 'src\DqixDesktop\Models\DqixThumbnailScheduler.cs'
        'DqixModelRaster.cs' = 'src\DqixDesktop\Models\DqixModelRaster.cs'
        'DqixThumbnailIdentity.cs' = 'src\DqixDesktop\Models\DqixThumbnailIdentity.cs'
        'DqixThumbnailGenerator.cs' = 'src\DqixDesktop\Models\DqixThumbnailGenerator.cs'
        'DqixMonsterNamingPilot.cs' = 'src\DqixDesktop\Models\DqixMonsterNamingPilot.cs'
        'DqixMonsterRelationshipProvider.cs' = 'src\DqixDesktop\Models\DqixMonsterRelationshipProvider.cs'
        'DqixMovieResource.cs' = 'src\DqixDesktop\Media\DqixMovieResource.cs'
        'DqixMovieTools.cs' = 'src\DqixDesktop\Media\DqixMovieTools.cs'
        'DqixNarc.cs' = 'src\DqixDesktop\Containers\DqixNarc.cs'
        'DqixNitroCell.cs' = 'src\DqixDesktop\Graphics\DqixNitroCell.cs'
        'DqixNitroCellView.cs' = 'src\DqixDesktop\Graphics\DqixNitroCellView.cs'
        'DqixOverlayEvidence.cs' = 'src\DqixDesktop\Data\DqixOverlayEvidence.cs'
        'DqixPaletteContexts.cs' = 'src\DqixDesktop\Graphics\DqixPaletteContexts.cs'
        'DqixPlayerAnimationCapture.cs' = 'src\DqixDesktop\Player\DqixPlayerAnimationCapture.cs'
        'DqixPlayerAnimationSampler.cs' = 'src\DqixDesktop\Player\DqixPlayerAnimationSampler.cs'
        'DqixPlayerAssemblyEvidence.cs' = 'src\DqixDesktop\Player\DqixPlayerAssemblyEvidence.cs'
        'DqixPlayerCompatibilityReport.cs' = 'src\DqixDesktop\Player\DqixPlayerCompatibilityReport.cs'
        'DqixPlayerModelContextResolver.cs' = 'src\DqixDesktop\Player\DqixPlayerModelContextResolver.cs'
        'DqixPlayerPreview.cs' = 'src\DqixDesktop\Player\DqixPlayerPreview.cs'
        'DqixPlayerPreviewBrowser.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewBrowser.cs'
        'DqixPlayerPreviewMeshProvider.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewMeshProvider.cs'
        'DqixPlayerPreviewRenderAdapter.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewRenderAdapter.cs'
        'DqixPlayerPreviewSession.cs' = 'src\DqixDesktop\Player\DqixPlayerPreviewSession.cs'
        'DqixPlayerStage0.cs' = 'src\DqixDesktop\Player\DqixPlayerStage0.cs'
        'DqixPlayerStage0Panel.cs' = 'src\DqixDesktop\Player\DqixPlayerStage0Panel.cs'
        'DqixPlayerStage1.cs' = 'src\DqixDesktop\Player\DqixPlayerStage1.cs'
        'DqixPortableProject.cs' = 'src\DqixDesktop\Core\DqixPortableProject.cs'
        'DqixPreparationCache.cs' = 'src\DqixDesktop\Preparation\DqixPreparationCache.cs'
        'DqixPreparationFiles.cs' = 'src\DqixDesktop\Preparation\DqixPreparationFiles.cs'
        'DqixPreviewExport.cs' = 'src\DqixDesktop\Export\DqixPreviewExport.cs'
        'DqixPreviewTiming.cs' = 'src\DqixDesktop\Export\DqixPreviewTiming.cs'
        'DqixRawMaterialContext.cs' = 'src\DqixDesktop\Graphics\DqixRawMaterialContext.cs'
        'DqixResearchPanel.cs' = 'src\DqixDesktop\Research\DqixResearchPanel.cs'
        'DqixResearchSession.cs' = 'src\DqixDesktop\Research\DqixResearchSession.cs'
        'DqixResearchWindow.cs' = 'src\DqixDesktop\Research\DqixResearchWindow.cs'
        'DqixResearchWorkflow.cs' = 'src\DqixDesktop\Research\DqixResearchWorkflow.cs'
        'DqixResourceAccess.cs' = 'src\DqixDesktop\Core\DqixResourceAccess.cs'
        'DqixRomImport.cs' = 'src\DqixDesktop\Containers\DqixRomImport.cs'
        'DqixNestedMemberData.cs' = 'src\DqixDesktop\Containers\DqixNestedMemberData.cs'
        'DqixRomSymbolExtractor.cs' = 'src\DqixDesktop\Symbols\DqixRomSymbolExtractor.cs'
        'DqixRuntimeResourceRoles.cs' = 'src\DqixDesktop\Data\DqixRuntimeResourceRoles.cs'
        'DqixSavedSelections.cs' = 'src\DqixDesktop\Shell\DqixSavedSelections.cs'
        'DqixScriptStrings.cs' = 'src\DqixDesktop\Data\DqixScriptStrings.cs'
        'DqixSpritePreview.cs' = 'src\DqixDesktop\Graphics\DqixSpritePreview.cs'
        'DqixSymbolNativeAudit.cs' = 'src\DqixDesktop\Analysis\DqixSymbolNativeAudit.cs'
        'DqixSymbols.cs' = 'src\DqixDesktop\Symbols\DqixSymbols.cs'
        'DqixTextureEvidence.cs' = 'src\DqixDesktop\Graphics\DqixTextureEvidence.cs'
        'DqixTextureGapAnalysis.cs' = 'src\DqixDesktop\Analysis\DqixTextureGapAnalysis.cs'
        'DqixTextureRoundTrip.cs' = 'src\DqixDesktop\Analysis\DqixTextureRoundTrip.cs'
        'DqixUniversalInventory.cs' = 'src\DqixDesktop\Data\DqixUniversalInventory.cs'
        'DqixMonsterPage.cs' = 'src\DqixDesktop\Shell\DqixMonsterPage.cs'
        'DqixEquipmentItemPage.cs' = 'src\DqixDesktop\Shell\DqixEquipmentItemPage.cs'
        'DqixSemanticIndex.cs' = 'src\DqixDesktop\Data\DqixSemanticIndex.cs'
        'DqixWork.cs' = 'src\DqixDesktop\Core\DqixWork.cs'
        'Test-DqixMonsterSweepChecks.cs' = 'src\DqixDesktop\Tests\Test-DqixMonsterSweepChecks.cs'
        'Test-DqixNativeGeometryEvidence.cs' = 'src\DqixDesktop\Tests\Test-DqixNativeGeometryEvidence.cs'
        'Test-DqixQuadEvidence.cs' = 'src\DqixDesktop\Tests\Test-DqixQuadEvidence.cs'
        'DqixRenderContract.cs' = 'src\DqixRendering\RenderContract.cs'
        'DqixRenderSceneBinary.cs' = 'src\DqixRendering\RenderSceneBinary.cs'
        'DqixRenderGl.cs' = 'src\DqixRendering.OpenGL\Gl.cs'
        'DqixRenderWgl.cs' = 'src\DqixRendering.OpenGL\WglContext.cs'
        'DqixRenderEgl.cs' = 'src\DqixRendering.OpenGL\EglContext.cs'
        'DqixRenderOpenGL.cs' = 'src\DqixRendering.OpenGL\OpenGLRenderBackend.cs'
    }
    foreach ($name in $rootNames) {
        if ($moved.ContainsKey($name)) { $path = Join-Path $Root $moved[$name] } else { $path = Join-Path $Root $name }
        if (Test-Path -LiteralPath $path -PathType Leaf) { $all += $path }
    }
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $all = @($all | Where-Object { $seen.Add([IO.Path]::GetFullPath($_)) })
    if ($OutputAssembly) {
        Add-Type -Path $all -ReferencedAssemblies $refs -OutputAssembly $OutputAssembly -OutputType Library -IgnoreWarnings -ErrorAction Stop
    } else {
        Add-Type -Path $all -ReferencedAssemblies $refs -IgnoreWarnings -ErrorAction Stop
    }
}
