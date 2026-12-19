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
    $refs = @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml','Accessibility',[Management.Automation.PSObject].Assembly.Location,
        (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll')) + @($References)
    $refs = @($refs | Select-Object -Unique)
    $rootNames = @('DqixMovieTools.cs','DqixMovieResource.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixSpritePreview.cs','DqixBrowserAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixPortableProject.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixBrowserShellModel.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixAllFilesBrowser.cs','DqixGameplayData.cs','DqixWork.cs','DqixArchiveExtraction.cs','DqixResourceAccess.cs','DqixUniversalInventory.cs','DqixCensusRules.cs','DqixDurableJson.cs','DqixAreaScenes.cs','DqixAreaModelManifest.cs','DqixMapGeometryExport.cs','DqixExportRules.cs','DqixPreparationFiles.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixCollision.cs','DqixCollisionView.cs','DqixLzDecompressor.cs')
    $all = @($Paths) + @(Get-DqixHostCoreSources $Root)
    $needsShell = @($Paths | Where-Object { $_ -match 'DqixTextureViewer\.cs$' }).Count -gt 0
    if ($needsShell) { $all += @(Get-DqixHostAppSources $Root) }
    foreach ($name in $rootNames) {
        $path = Join-Path $Root $name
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
