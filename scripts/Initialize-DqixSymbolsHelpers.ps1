[CmdletBinding()]
param([string[]]$AdditionalHelperPaths=@())
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
function Get-DqixSymbolsHelperFingerprint([string[]]$Paths){
    $sha=[Security.Cryptography.SHA256]::Create()
    try{
        $hashes=foreach($path in $Paths){
            $bytes=[IO.File]::ReadAllBytes($path)
            [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')
        }
        return ($hashes -join ':')
    }finally{$sha.Dispose()}
}
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixAllFilesBrowser.cs','DqixResourceAccess.cs','DqixWork.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
     'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreviewSession.cs','DqixModelPreview.cs','DqixEmptyGeometryLabelCatalog.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixNestedMemberData.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs',
     'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixPlayerStage0.cs','DqixPlayerStage0Panel.cs','DqixPlayerStage1.cs','DqixAudioBrowser.cs','DqixAudioInventory.cs','DqixPlayerPreview.cs','DqixPlayerAssemblyEvidence.cs','DqixAssetCoverage.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixGameplayData.cs','DqixCovGapExports.cs','DqixPreparationFiles.cs','DqixModelOptions.cs','DqixModelBounds3.cs','DqixModelGeometryTypes.cs','DqixModelCamera.cs','DqixModelFrame.cs','DqixModelMaterialTrack.cs','DqixModelTexture.cs','DqixModelWindowsGeometry.cs','DqixNsbtxBanks.cs','DqixThumbnailPolicies.cs','DqixRelationMemberData.cs','DqixNsbmdModel.cs','DqixNsbmdReader.cs','DqixPackageZip.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWindow.cs','DqixMovieResource.cs','DqixCollisionView.cs')
$csSourcePaths = @{
    'DqixAdditiveCohort.cs' = 'src\DqixDesktop\Analysis\DqixAdditiveCohort.cs';
    'DqixAllFilesBrowser.cs' = 'src\DqixDesktop\Shell\DqixAllFilesBrowser.cs';
    'DqixAnimatedExport.cs' = 'src\DqixDesktop\Export\DqixAnimatedExport.cs';
    'DqixArchiveExtraction.cs' = 'src\DqixDesktop\Containers\DqixArchiveExtraction.cs';
    'DqixAreaModelManifest.cs' = 'src\DqixDesktop\Maps\DqixAreaModelManifest.cs';
    'DqixAreaScenes.cs' = 'src\DqixDesktop\Maps\DqixAreaScenes.cs';
    'DqixAssetCapability.cs' = 'src\DqixDesktop\Core\DqixAssetCapability.cs';
    'DqixAssetCapabilityAdapter.cs' = 'src\DqixDesktop\Core\DqixAssetCapabilityAdapter.cs';
    'DqixAssetContainers.cs' = 'src\DqixCore\Containers\DqixAssetContainers.cs';
    'DqixAssetCoverage.cs' = 'src\DqixDesktop\Analysis\DqixAssetCoverage.cs';
    'DqixAssetLinks.cs' = 'src\DqixDesktop\Data\DqixAssetLinks.cs';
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
    'DqixEquipmentInventoryModel.cs' = 'src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs';
    'DqixExplicitMeshManifest.cs' = 'src\DqixDesktop\Models\DqixExplicitMeshManifest.cs';
    'DqixExplicitMeshProvider.cs' = 'src\DqixDesktop\Models\DqixExplicitMeshProvider.cs';
    'DqixExportRules.cs' = 'src\DqixCore\Export\DqixExportRules.cs';
    'DqixFontMaskExtractor.cs' = 'src\DqixDesktop\Graphics\DqixFontMaskExtractor.cs';
    'DqixFonts.cs' = 'src\DqixDesktop\Graphics\DqixFonts.cs';
    'DqixGameplayData.cs' = 'src\DqixDesktop\Data\DqixGameplayData.cs';
    'DqixGp2Extractor.cs' = 'src\DqixCore\Containers\DqixGp2Extractor.cs';
    'DqixGpcVerifier.cs' = 'src\DqixCore\Containers\DqixGpcVerifier.cs';
    'DqixGraphics.cs' = 'src\DqixDesktop\Graphics\DqixGraphics.cs';
    'DqixIndexedPlayerMeshProvider.cs' = 'src\DqixDesktop\Player\DqixIndexedPlayerMeshProvider.cs';
    'DqixLzDecompressor.cs' = 'src\DqixCore\Containers\DqixLzDecompressor.cs';
    'DqixCovGapExports.cs' = 'src\DqixDesktop\Export\DqixCovGapExports.cs';
    'DqixMapGeometryExport.cs' = 'src\DqixDesktop\Maps\DqixMapGeometryExport.cs';
    'DqixMobiclip.cs' = 'src\DqixDesktop\Media\DqixMobiclip.cs';
    'DqixModelGeometry.cs' = 'src\DqixDesktop\Models\DqixModelGeometry.cs';
    'DqixModelPreviewSession.cs' = 'src\DqixModelSession\DqixModelPreviewSession.cs';
    'DqixModelOptions.cs' = 'src\DqixCore\Models\DqixModelOptions.cs';
    'DqixModelBounds3.cs' = 'src\DqixCore\Models\DqixModelBounds3.cs';
    'DqixModelWindowsGeometry.cs' = 'src\DqixDesktop\Models\DqixModelWindowsGeometry.cs';
    'DqixModelGeometryTypes.cs' = 'src\DqixCore\Models\DqixModelGeometryTypes.cs';
    'DqixModelCamera.cs' = 'src\DqixCore\Models\DqixModelCamera.cs';
    'DqixModelFrame.cs' = 'src\DqixCore\Models\DqixModelFrame.cs';
    'DqixModelMaterialTrack.cs' = 'src\DqixCore\Models\DqixModelMaterialTrack.cs';
    'DqixModelTexture.cs' = 'src\DqixCore\Models\DqixModelTexture.cs';
    'DqixThumbnailPolicies.cs' = 'src\DqixCore\Models\DqixThumbnailPolicies.cs';
    'DqixRelationMemberData.cs' = 'src\DqixCore\Data\DqixRelationMemberData.cs';
    'DqixNsbmdModel.cs' = 'src\DqixCore\Models\DqixNsbmdModel.cs';
    'DqixNsbmdReader.cs' = 'src\DqixCore\Models\DqixNsbmdReader.cs';
    'DqixNsbtxBanks.cs' = 'src\DqixCore\Models\DqixNsbtxBanks.cs';
    'DqixPackageZip.cs' = 'src\DqixDesktop\Containers\DqixPackageZip.cs';
    'DqixModelPreview.cs' = 'src\DqixDesktop\Models\DqixModelPreview.cs';
    'DqixEmptyGeometryLabelCatalog.cs' = 'src\DqixDesktop\Models\DqixEmptyGeometryLabelCatalog.cs';
    'DqixThumbnailMasterStore.cs' = 'src\DqixDesktop\Models\DqixThumbnailMasterStore.cs';
    'DqixThumbnailCache.cs' = 'src\DqixDesktop\Models\DqixThumbnailCache.cs';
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
    'DqixPreparationFiles.cs' = 'src\DqixCore\Preparation\DqixPreparationFiles.cs';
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
    'DqixSemanticIndex.cs' = 'src\DqixCore\Data\DqixSemanticIndex.cs';
    'DqixMonsterPage.cs' = 'src\DqixDesktop\Shell\DqixMonsterPage.cs';
    'DqixEquipmentItemPage.cs' = 'src\DqixDesktop\Shell\DqixEquipmentItemPage.cs';
    'DqixWork.cs' = 'src\DqixDesktop\Core\DqixWork.cs';
    'Test-DqixMonsterSweepChecks.cs' = 'src\DqixDesktop\Tests\Test-DqixMonsterSweepChecks.cs';
    'Test-DqixNativeGeometryEvidence.cs' = 'src\DqixDesktop\Tests\Test-DqixNativeGeometryEvidence.cs';
    'Test-DqixQuadEvidence.cs' = 'src\DqixDesktop\Tests\Test-DqixQuadEvidence.cs';
    'DqixModelResources.cs' = 'src\DqixDesktop\DqixModelResources.cs';
    'DqixResearchStore.cs' = 'src\DqixDesktop\DqixResearchStore.cs';
    'DqixTextureCatalog.cs' = 'src\DqixDesktop\DqixTextureCatalog.cs';
    'DqixTextureExport.cs' = 'src\DqixDesktop\DqixTextureExport.cs';
    'DqixTextureViewer.cs' = 'src\DqixDesktop\DqixTextureViewer.cs';
    'DqixViewerStartup.cs' = 'src\DqixDesktop\DqixViewerStartup.cs';
}
$helperPaths=@($helpers|ForEach-Object { if ($csSourcePaths.ContainsKey($_)) { Join-Path (Split-Path -Parent $PSScriptRoot) $csSourcePaths[$_] } else { Join-Path $PSScriptRoot $_ } })+@($AdditionalHelperPaths)
$helperPaths += @('src\DqixDesktop\DqixRow.cs','src\DqixDesktop\Shell\DqixShellLayout.cs','src\DqixDesktop\Shell\DqixThemedSplit.cs','src\DqixDesktop\Shell\DqixThemedTabs.cs','src\DqixDesktop\Shell\DqixWindowTheme.cs','src\DqixDesktop\Shell\DqixMenuTheme.cs','src\DqixDesktop\Shell\AllFilesPage.cs','src\DqixDesktop\Shell\AnimationsPage.cs','src\DqixDesktop\Shell\MoviesPage.cs','src\DqixDesktop\Shell\MovieListing.cs','src\DqixDesktop\Workspace\RuntimeLayout.cs','src\DqixDesktop\Workspace\BundledSources.cs','src\DqixDesktop\Workspace\WorkspaceLocator.cs','src\DqixDesktop\Workspace\WorkspaceContract.cs','src\DqixDesktop\Workspace\SourceRepairDialog.cs','src\DqixDesktop\Workspace\WorkspaceRepair.cs','src\DqixDesktop\Workspace\PreparedPaths.cs','src\DqixDesktop\Workspace\PreparedWorkspaceStatus.cs','src\DqixDesktop\Workspace\StartupService.cs','src\DqixDesktop\Workspace\BuildActivation.cs','src\DqixDesktop\Workspace\SectionCheck.cs','src\DqixDesktop\Workspace\CheckpointLocator.cs','src\DqixDesktop\Preparation\PreparationPaths.cs','src\DqixDesktop\Preparation\AtomicFile.cs','tests\host\DqixPowerShellHost.cs','tests\host\DqixRowPowerShell.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) }
$helperPaths += @('DqixUniversalInventory.cs','DqixCensusRules.cs','DqixSemanticIndex.cs','DqixMonsterPage.cs','DqixEquipmentItemPage.cs') | ForEach-Object { Join-Path (Split-Path -Parent $PSScriptRoot) $csSourcePaths[$_] }
$helperPaths += @('src\DqixRendering\RenderContract.cs','src\DqixRendering\RenderSceneBinary.cs','src\DqixRendering.OpenGL\Gl.cs','src\DqixRendering.OpenGL\WglContext.cs','src\DqixRendering.OpenGL\EglContext.cs','src\DqixRendering.OpenGL\OpenGLRenderBackend.cs') | ForEach-Object { Join-Path (Split-Path -Parent $PSScriptRoot) $_ }
$fingerprint=Get-DqixSymbolsHelperFingerprint $helperPaths
if('DqixSymbolLibrary' -as [type]){
    $loaded=Get-Variable -Name DqixSymbolsHelperFingerprint -Scope Global -ErrorAction SilentlyContinue
    if($null -eq $loaded -or $loaded.Value -cne $fingerprint){throw 'Symbols helpers already loaded without matching source fingerprints; use a fresh process.'}
    return
}
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml','Accessibility','System.Numerics',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$cacheDirectory=$env:DQIX_COMPILE_CACHE
$loadedFromCache=$false
if(![String]::IsNullOrWhiteSpace($cacheDirectory)){
    $uniqueHelperPaths=@($helperPaths|Select-Object -Unique)
    $sha=[Security.Cryptography.SHA256]::Create()
    $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint+"`n"+($refs -join "`n"))))).Replace('-','').ToLowerInvariant()
    $sha.Dispose()
    [void][IO.Directory]::CreateDirectory($cacheDirectory)
    $dll=Join-Path $cacheDirectory ('dqix-symbols-'+$key+'.dll')
    $cacheWaitMs=180000
    if($env:DQIX_COMPILE_CACHE_WAIT_MS -match '^\d+$'){$cacheWaitMs=[Math]::Min(3600000,[int]$env:DQIX_COMPILE_CACHE_WAIT_MS)}
    if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
        $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompileSymbols_'+$key.Substring(0,24)))
        $owned=$false
        try{
            try{$owned=$mutex.WaitOne($cacheWaitMs)}catch [Threading.AbandonedMutexException]{$owned=$true}
            if($owned -and !(Test-Path -LiteralPath $dll -PathType Leaf)){
                $tempDll=Join-Path $cacheDirectory ('dqix-symbols-'+$key+'.'+$PID+'.'+[guid]::NewGuid().ToString('N')+'.tmp.dll')
                $compiler=Join-Path ([IO.Path]::GetTempPath()) ('dqix-sc-'+[guid]::NewGuid().ToString('N').Substring(0,8))
                [void][IO.Directory]::CreateDirectory($compiler)
                $oldTemp=$env:TEMP;$oldTmp=$env:TMP
                try{
                    $env:TEMP=$compiler;$env:TMP=$compiler
                    Add-Type -Path $uniqueHelperPaths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -IgnoreWarnings -ErrorAction Stop
                    try{[IO.File]::Move($tempDll,$dll)}catch{if(!(Test-Path -LiteralPath $dll -PathType Leaf)){throw}}
                }finally{
                    $env:TEMP=$oldTemp;$env:TMP=$oldTmp
                    Remove-Item -LiteralPath $compiler -Recurse -Force -ErrorAction SilentlyContinue
                    if(Test-Path -LiteralPath $tempDll){Remove-Item -LiteralPath $tempDll -Force -ErrorAction SilentlyContinue}
                }
            }
        }finally{
            if($owned){try{$mutex.ReleaseMutex()}catch{}}
            $mutex.Dispose()
        }
    }
    if(Test-Path -LiteralPath $dll -PathType Leaf){
        foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
        Add-Type -Path $dll -ErrorAction Stop
        $loadedFromCache=$true
    }
}
if(!$loadedFromCache){
    $compiler=Join-Path ([IO.Path]::GetTempPath()) ('dqix-sc-'+[guid]::NewGuid().ToString('N').Substring(0,8))
    [void][IO.Directory]::CreateDirectory($compiler)
    $oldTemp=$env:TEMP;$oldTmp=$env:TMP
    try{
        $env:TEMP=$compiler;$env:TMP=$compiler
        # DqixFileSafety can load DqixPreparationFiles.cs before this script runs. Compile the helper
        # closure to a separate assembly, as the cache path does, so Add-Type does not reject the
        # already loaded type and the closure still resolves it.
        $tempDll=Join-Path $compiler 'dqix-symbols-nocache.dll'
        Add-Type -Path $helperPaths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -IgnoreWarnings -ErrorAction Stop
        foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
        Add-Type -Path $tempDll -ErrorAction Stop
    }finally{
        $env:TEMP=$oldTemp;$env:TMP=$oldTmp
        Remove-Item -LiteralPath $compiler -Recurse -Force -ErrorAction SilentlyContinue
    }
}
if((Get-DqixSymbolsHelperFingerprint $helperPaths) -cne $fingerprint){throw 'Symbols helpers changed during compilation; use a fresh process.'}
$global:DqixSymbolsHelperFingerprint=$fingerprint
