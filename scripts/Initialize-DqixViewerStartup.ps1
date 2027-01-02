[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [string]$ManifestDirectory,
    [string]$SavedSelectionDirectory,
    [string]$DataWorkspace,
    [Parameter(Mandatory=$true)][string]$CacheDirectory,
    [Parameter(Mandatory=$true)][hashtable]$ProgressState,
    [Parameter(Mandatory=$true)][Threading.CancellationToken]$CancellationToken
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$catalog=$null
try {
    $ProgressState.Phase='Reading validated checkpoint'
    $CancellationToken.ThrowIfCancellationRequested()
    $checkpointFile=(Resolve-Path -LiteralPath $CheckpointPath).Path
    . "$PSScriptRoot\DqixWorkspace.ps1"
    Assert-DqixNoPendingRepair ([IO.Path]::GetDirectoryName($checkpointFile))
    $checkpointHash=(Get-FileHash -LiteralPath $checkpointFile -Algorithm SHA256).Hash
    $checkpoint=Get-Content -LiteralPath $checkpointFile -Raw -Encoding UTF8|ConvertFrom-Json
    if((Get-FileHash -LiteralPath $checkpointFile -Algorithm SHA256).Hash -cne $checkpointHash){throw 'Checkpoint changed while reading.'}
    $checkpointBuild = Split-Path -Parent (Split-Path -Parent $checkpointFile)
    if ($checkpoint.PSObject.Properties['DataWorkspace'] -and $checkpoint.DataWorkspace) {
        $recordedDataWorkspace = [string]$checkpoint.DataWorkspace
        if (![IO.Path]::IsPathRooted($recordedDataWorkspace)) { $recordedDataWorkspace = Join-Path $checkpointBuild $recordedDataWorkspace }
        if ($DataWorkspace -and [IO.Path]::GetFullPath($DataWorkspace) -ine [IO.Path]::GetFullPath($recordedDataWorkspace)) { throw 'DataWorkspace differs from selected checkpoint.' }
        $DataWorkspace = $recordedDataWorkspace
    }
    if (!$DataWorkspace) { $DataWorkspace = (Split-Path -Parent $PSScriptRoot) }
    . "$PSScriptRoot\DqixFileSafety.ps1"
    $DataWorkspace = Get-DqixLocalPath $DataWorkspace
    Assert-DqixNoPendingRepair $DataWorkspace
    if (!('DqixDatabaseSchema' -as [type])) {
        Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Data\DqixDatabaseSchema.cs') -ReferencedAssemblies System.Web.Extensions, System.Core
    }
    $database = [DqixDatabaseSchema]::Check($DataWorkspace)
    if (!$database.Usable) { throw $database.Reason }
    if($checkpoint.SchemaVersion -ne 1 -or $checkpoint.Status -ne 'validated' -or !$checkpoint.ArtifactValidated -or $checkpoint.PublicationPerformed){throw 'Viewer checkpoint is not a validated private cohort.'}
    if(!$ManifestDirectory){$ManifestDirectory=$checkpoint.ManifestDirectory}
    if(![IO.Path]::IsPathRooted($ManifestDirectory)){ $ManifestDirectory = Join-Path $checkpointBuild $ManifestDirectory }
    $recordedManifestDirectory = [string]$checkpoint.ManifestDirectory
    if(!$recordedManifestDirectory){ throw 'Checkpoint names no manifest directory.' }
    if(![IO.Path]::IsPathRooted($recordedManifestDirectory)){ $recordedManifestDirectory = Join-Path $checkpointBuild $recordedManifestDirectory }
    $manifests=(Resolve-Path -LiteralPath $ManifestDirectory).Path.TrimEnd('\')
    Assert-DqixNoPendingRepair $manifests
    if($manifests -ine [IO.Path]::GetFullPath($recordedManifestDirectory).TrimEnd('\')){throw 'ManifestDirectory differs from selected checkpoint.'}
    $helpers=@('DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
        'DqixTextureEvidence.cs','DqixTextureInspectorModels.cs','DqixTextureInspector.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixEmptyGeometryLabelCatalog.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixNestedMemberData.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixPortableProject.cs','DqixDecompReference.cs','DqixResearchStore.cs','DqixMonsterRelationshipProvider.cs','DqixBrowserShellModel.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs',
        'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerStage0.cs','DqixPlayerStage0Panel.cs','DqixPlayerStage1.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs', 'DqixAllFilesBrowser.cs','DqixResourceAccess.cs','DqixGameplayData.cs','DqixWork.cs','DqixArchiveExtraction.cs','DqixPlayerPreview.cs','DqixPlayerAssemblyEvidence.cs','DqixAssetCoverage.cs','DqixAudioInventory.cs','DqixMovieTools.cs','DqixMovieResource.cs','DqixMobiclip.cs')
    $helpers += 'DqixLzDecompressor.cs','DqixCovGapExports.cs','DqixNarc.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixCollisionView.cs'
    $helpers += 'DqixDurableJson.cs'
    $helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixPreparationFiles.cs')
    $helpers += @('DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs')
    $helpers += @('DqixUniversalInventory.cs','DqixCensusRules.cs')
    $helpers += @('DqixSemanticIndex.cs','DqixMonsterPage.cs','DqixEquipmentItemPage.cs')
    $bound=@($helpers)+@('Start-DqixTextureViewer.ps1','Initialize-DqixViewerStartup.ps1','DqixFileSafety.ps1','DqixPreparationFiles.cs','DqixWorkspace.ps1','DqixGraphicsAdmission.ps1','dqix-sprite-layout-evidence.json','dqix-language-evidence.json')
    $bound += 'dqix-monster-naming-pilot-sources.json'
    $bound += 'Open-DqixSourceRepair.ps1'
    $bound += 'DqixResourcePackages.ps1'
    $hashes=@{}
    foreach($name in $bound){
        $helperPath=$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })
        if (!(Test-Path -LiteralPath $helperPath -PathType Leaf)) { throw "Required viewer startup dependency is missing: $name" }
        $hashes[$name]=(Get-FileHash -LiteralPath $helperPath -Algorithm SHA256 -ErrorAction Stop).Hash
    }
    $ProgressState.Phase='Compiling verified viewer helpers'
    $framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    $wpf=Join-Path $framework 'WPF'
    $helperPaths=@($helpers|ForEach-Object {$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })})
    $helperPaths += @('src\DqixDesktop\DqixRow.cs','src\DqixDesktop\Shell\DqixShellLayout.cs','src\DqixDesktop\Shell\DqixThemedSplit.cs','src\DqixDesktop\Shell\DqixThemedTabs.cs','src\DqixDesktop\Shell\DqixWindowTheme.cs','src\DqixDesktop\Shell\DqixMenuTheme.cs','src\DqixDesktop\Shell\AllFilesPage.cs','src\DqixDesktop\Shell\AnimationsPage.cs','src\DqixDesktop\Shell\MoviesPage.cs','src\DqixDesktop\Shell\MovieListing.cs','src\DqixDesktop\Workspace\RuntimeLayout.cs','src\DqixDesktop\Workspace\BundledSources.cs','src\DqixDesktop\Workspace\WorkspaceLocator.cs','src\DqixDesktop\Workspace\WorkspaceContract.cs','src\DqixDesktop\Workspace\SourceRepairDialog.cs','src\DqixDesktop\Workspace\WorkspaceRepair.cs','src\DqixDesktop\Workspace\PreparedPaths.cs','src\DqixDesktop\Workspace\PreparedWorkspaceStatus.cs','src\DqixDesktop\Workspace\StartupService.cs','src\DqixDesktop\Workspace\BuildActivation.cs','src\DqixDesktop\Workspace\SectionCheck.cs','src\DqixDesktop\Workspace\CheckpointLocator.cs','src\DqixDesktop\Preparation\PreparationPaths.cs','src\DqixDesktop\Preparation\AtomicFile.cs','tests\host\DqixPowerShellHost.cs','tests\host\DqixRowPowerShell.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) }
    $helperPaths += (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixModelSession\DqixModelPreviewSession.cs')
    $refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml','Accessibility','System.Numerics',
        (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
    $renderHelpers = @('src\DqixRendering\RenderContract.cs','src\DqixRendering\RenderSceneBinary.cs','src\DqixRendering.OpenGL\Gl.cs','src\DqixRendering.OpenGL\WglContext.cs','src\DqixRendering.OpenGL\EglContext.cs','src\DqixRendering.OpenGL\OpenGLRenderBackend.cs')
    foreach ($renderRel in $renderHelpers) {
        $renderPath = Join-Path (Split-Path -Parent $PSScriptRoot) $renderRel
        if (!(Test-Path -LiteralPath $renderPath -PathType Leaf)) { throw "Required GPU rendering source is missing: $renderRel" }
        $hashes[$renderRel] = (Get-FileHash -LiteralPath $renderPath -Algorithm SHA256 -ErrorAction Stop).Hash
        $helperPaths += $renderPath
    }
    function Compile-DqixViewerHelperAssembly {
        $tempDll=Join-Path ([IO.Path]::GetTempPath()) ('dqix-viewer-'+[guid]::NewGuid().ToString('N')+'.dll')
        try{
            Add-Type -Path $helperPaths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -IgnoreWarnings -ErrorAction Stop
            foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
            Add-Type -Path $tempDll -ErrorAction Stop
        }finally{
            Remove-Item -LiteralPath $tempDll -Force -ErrorAction SilentlyContinue
        }
    }
    $compileCacheDirectory=$env:DQIX_COMPILE_CACHE
    if(![String]::IsNullOrWhiteSpace($compileCacheDirectory)){
        $fingerprint=(@($hashes.Keys|Sort-Object|ForEach-Object {$_+'='+$hashes[$_]}) -join "`n")
        $uniqueHelperPaths=@($helperPaths|Select-Object -Unique)
        $sha=[Security.Cryptography.SHA256]::Create()
        $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint+"`n"+($refs -join "`n"))))).Replace('-','').ToLowerInvariant()
        $sha.Dispose()
        [void][IO.Directory]::CreateDirectory($compileCacheDirectory)
        $dll=Join-Path $compileCacheDirectory ('dqix-viewer-'+$key+'.dll')
        $cacheWaitMs=180000
        if($env:DQIX_COMPILE_CACHE_WAIT_MS -match '^\d+$'){$cacheWaitMs=[Math]::Min(3600000,[int]$env:DQIX_COMPILE_CACHE_WAIT_MS)}
        if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
            $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompileViewer_'+$key.Substring(0,24)))
            $owned=$false
            try{
                try{$owned=$mutex.WaitOne($cacheWaitMs)}catch [Threading.AbandonedMutexException]{$owned=$true}
                if($owned -and !(Test-Path -LiteralPath $dll -PathType Leaf)){
                    $tempDll=Join-Path $compileCacheDirectory ('dqix-viewer-'+$key+'.'+$PID+'.'+[guid]::NewGuid().ToString('N')+'.tmp.dll')
                    try{
                        Add-Type -Path $uniqueHelperPaths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -IgnoreWarnings -ErrorAction Stop
                        try{[IO.File]::Move($tempDll,$dll)}catch{if(!(Test-Path -LiteralPath $dll -PathType Leaf)){throw}}
                    }finally{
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
        }else{
            Compile-DqixViewerHelperAssembly
        }
    }else{
        Compile-DqixViewerHelperAssembly
    }
    $CancellationToken.ThrowIfCancellationRequested()
    $resourcePackages=$null;$fontPin=$null;$symbolPackage=$null;$symbolPin=$null;$fontEntries=0;$symbolEntries=0
    if($checkpoint.PSObject.Properties['ResourcePackages']){
        $ProgressState.Phase='Verifying ROM-bound fonts and candidate symbols'
        . "$PSScriptRoot\DqixResourcePackages.ps1"
        Confirm-DqixResourcePackages $DataWorkspace $checkpoint.RomSHA256 $checkpoint.ResourcePackages $CancellationToken
        $ProgressState.Phase='Decoding verified font masks and symbol candidates'
        $resourcePackages=$checkpoint.ResourcePackages
        foreach($package in $resourcePackages.Packages){
            if($package.Kind-ceq 'fonts'){
                $fontPin=$package.ManifestSHA256
                $fonts=[DqixFontLibrary]::new($DataWorkspace,$null,$fontPin)
                foreach($entry in $fonts.Manifest.Entries){$CancellationToken.ThrowIfCancellationRequested();$image=$fonts.ReadNative($entry.Id);if($null-ne $image){$image.Dispose()}}
                $fontEntries=$fonts.Manifest.EntryCount
            }else{
                $symbolPackage=$package.Directory;$symbolPin=$package.ManifestSHA256
                $symbols=[DqixSymbolLibrary]::new($DataWorkspace,$symbolPackage,$symbolPin,$null)
                foreach($entry in $symbols.Manifest.Entries){foreach($context in $entry.Contexts){
                    $CancellationToken.ThrowIfCancellationRequested()
                    if($context.Status-cne 'candidate-palette-unverified'){throw 'ROM-generated symbols must remain explicitly unverified candidates.'}
                    $image=$symbols.ReadNative($entry.Id,$context.Id,$false,$true);$image.Dispose()
                }}
                $symbolEntries=$symbols.Manifest.Entries.Length
            }
        }
        if($fontEntries-ne 539 -or $symbolEntries-ne 53){throw 'Prepared font/symbol slice has unexpected entry counts.'}
    }
    $ProgressState.Phase='Verifying sprite layout approvals'
    . "$PSScriptRoot\DqixGraphicsAdmission.ps1"
    $approvals=Read-DqixSpriteLayoutEvidence "$PSScriptRoot\..\data\dqix-sprite-layout-evidence.json" $DataWorkspace $true
    $keys=[string[]]@($approvals.Values|ForEach-Object {$_.Source+[char]0+$_.SourceSHA256.ToLowerInvariant()})
    $inputs=[Collections.Generic.List[DqixStartupInput]]::new()
    foreach($manifest in $checkpoint.Manifests){
        if([IO.Path]::GetFileName($manifest.Name) -cne $manifest.Name){throw 'Invalid checkpoint manifest filename.'}
        $item=[DqixStartupInput]::new();$item.Path=Join-Path $manifests $manifest.Name;$item.SHA256=$manifest.SHA256
        $item.Csv=$manifest.Name -cin @('assets.csv','occurrences.csv','obg-sources.csv')
        $inputs.Add($item)
    }
    foreach($name in $bound){
        $boundPath=$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })
        $item=[DqixStartupInput]::new();$item.Path=$boundPath;$item.SHA256=$hashes[$name];$inputs.Add($item)
    }
    $item=[DqixStartupInput]::new();$item.Path=$checkpointFile;$item.SHA256=$checkpointHash;$inputs.Add($item)
    $callback=[Action[string]]{
        param($message)
        $ProgressState.Phase=$message
        if($message.StartsWith('REBUILD',[StringComparison]::Ordinal)){
            $ProgressState.Notice=$message
            Write-Warning $message
        }
    }
    $catalog=[DqixViewerStartup]::Load($manifests,[IO.Path]::GetFullPath($CacheDirectory),'dqix-startup-v2-exact-rfc4180',$inputs.ToArray(),$CancellationToken,$callback)
    $ProgressState.Phase='Checking canonical associations and search indexes'
    $library=[DqixViewerLibrary]::new($catalog,$manifests,$keys)
    $modelOptions=[DqixModelOptions]::new()
    $modelOptions.Workspace=$DataWorkspace
    $modelOptions.CodeDirectory=(Split-Path -Parent $PSScriptRoot)
    if ($SavedSelectionDirectory) { $modelOptions.PreviewProtectedDirectories.Add([IO.Path]::GetFullPath($SavedSelectionDirectory)) }
    $modelOptions.CacheDirectory=Join-Path $DataWorkspace 'VIEWER_USER_DATA\model-cache'
    foreach($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs')){$modelOptions.HelperHashes.Add($name,$hashes[$name])}
    $library.ModelOptions=$modelOptions
    $modelOptions.HelperHashes.Add('DqixAreaScenes.cs',$hashes['DqixAreaScenes.cs'])
    $modelOptions.HelperHashes.Add('DqixMapGeometryExport.cs',$hashes['DqixMapGeometryExport.cs'])
    $modelOptions.HelperHashes.Add('DqixCollision.cs',$hashes['DqixCollision.cs'])
    $CancellationToken.ThrowIfCancellationRequested()
    if($library.Items.Count -ne $checkpoint.CanonicalAssets -or $library.OccurrenceCount -ne $checkpoint.Occurrences){throw 'Catalog counts differ from validated checkpoint.'}
    $maps=[Management.Automation.PSObject[]]@()
    if($catalog.HasTable('obg-sources.csv')){$maps=$catalog.Table('obg-sources.csv').Materialize()}
    $store=$null
    if($SavedSelectionDirectory){
        $ProgressState.Phase='Validating saved-selection identities and protected paths'
        $store=[DqixSavedSelections]::new($library,[IO.Path]::GetFullPath($SavedSelectionDirectory),$CancellationToken)
    }
    $CancellationToken.ThrowIfCancellationRequested()
    $ProgressState.Phase='Verified catalog ready'
    [pscustomobject]@{Library=$library;Maps=$maps;SavedSelections=$store;Checkpoint=$checkpointFile;DataWorkspace=$DataWorkspace;ManifestDirectory=$manifests;CacheState=$catalog.CacheState;Fingerprint=$catalog.Fingerprint;
        ResourcePackages=$resourcePackages;FontManifestSHA256=$fontPin;SymbolPackageRelative=$symbolPackage;SymbolManifestSHA256=$symbolPin;FontEntries=$fontEntries;SymbolEntries=$symbolEntries}
    $catalog=$null
} finally {
    if($null -ne $catalog){$catalog.Dispose()}
}
