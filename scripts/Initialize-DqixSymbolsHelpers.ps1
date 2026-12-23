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
     'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs',
     'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixAudioInventory.cs','DqixPlayerPreview.cs','DqixPlayerAssemblyEvidence.cs','DqixAssetCoverage.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs','DqixGameplayData.cs','DqixPreparationFiles.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWindow.cs','DqixMovieResource.cs','DqixCollisionView.cs')
$helperPaths=@($helpers|ForEach-Object {$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) })})+@($AdditionalHelperPaths)
$helperPaths += @('DqixUniversalInventory.cs','DqixCensusRules.cs','src\DqixDesktop\DqixRow.cs','src\DqixDesktop\Shell\DqixShellLayout.cs','src\DqixDesktop\Shell\DqixThemedSplit.cs','src\DqixDesktop\Shell\DqixThemedTabs.cs','src\DqixDesktop\Shell\DqixWindowTheme.cs','src\DqixDesktop\Shell\DqixMenuTheme.cs','src\DqixDesktop\Shell\AllFilesPage.cs','src\DqixDesktop\Shell\AnimationsPage.cs','src\DqixDesktop\Shell\MoviesPage.cs','src\DqixDesktop\Shell\MovieListing.cs','src\DqixDesktop\Workspace\RuntimeLayout.cs','src\DqixDesktop\Workspace\BundledSources.cs','src\DqixDesktop\Workspace\WorkspaceLocator.cs','src\DqixDesktop\Workspace\WorkspaceContract.cs','src\DqixDesktop\Workspace\SourceRepairDialog.cs','src\DqixDesktop\Workspace\WorkspaceRepair.cs','src\DqixDesktop\Workspace\PreparedPaths.cs','src\DqixDesktop\Workspace\PreparedWorkspaceStatus.cs','src\DqixDesktop\Workspace\StartupService.cs','src\DqixDesktop\Workspace\BuildActivation.cs','src\DqixDesktop\Workspace\SectionCheck.cs','src\DqixDesktop\Workspace\CheckpointLocator.cs','src\DqixDesktop\Preparation\PreparationPaths.cs','src\DqixDesktop\Preparation\AtomicFile.cs','tests\host\DqixPowerShellHost.cs','tests\host\DqixRowPowerShell.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } else { Join-Path $PSScriptRoot $_ }) }
$fingerprint=Get-DqixSymbolsHelperFingerprint $helperPaths
if('DqixSymbolLibrary' -as [type]){
    $loaded=Get-Variable -Name DqixSymbolsHelperFingerprint -Scope Global -ErrorAction SilentlyContinue
    if($null -eq $loaded -or $loaded.Value -cne $fingerprint){throw 'Symbols helpers already loaded without matching source fingerprints; use a fresh process.'}
    return
}
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml','Accessibility',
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
                $compiler=Join-Path $PSScriptRoot ('SYMBOL_BUILD_WORK\compiler-'+[guid]::NewGuid().ToString('N'))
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
    $compiler=Join-Path $PSScriptRoot ('SYMBOL_BUILD_WORK\compiler-'+[guid]::NewGuid().ToString('N'))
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
