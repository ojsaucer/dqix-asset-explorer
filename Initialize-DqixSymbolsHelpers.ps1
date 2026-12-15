[CmdletBinding()]
param([string[]]$AdditionalHelperPaths=@())
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixAllFilesBrowser.cs','DqixResourceAccess.cs','DqixWork.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
     'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs',
     'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixAudioInventory.cs','DqixPlayerPreview.cs','DqixPlayerAssemblyEvidence.cs','DqixAssetCoverage.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helperPaths=@($helpers|ForEach-Object {Join-Path $PSScriptRoot $_})+@($AdditionalHelperPaths)
$fingerprint=(@($helperPaths|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}) -join ':')
if('DqixSymbolLibrary' -as [type]){
    $loaded=Get-Variable -Name DqixSymbolsHelperFingerprint -Scope Global -ErrorAction SilentlyContinue
    if($null -eq $loaded -or $loaded.Value -cne $fingerprint){throw 'Symbols helpers already loaded without matching source fingerprints; use a fresh process.'}
    return
}
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$compiler=Join-Path $PSScriptRoot ('SYMBOL_BUILD_WORK\compiler-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($compiler)
$oldTemp=$env:TEMP;$oldTmp=$env:TMP
try{
    $env:TEMP=$compiler;$env:TMP=$compiler
    Add-Type -Path $helperPaths -ReferencedAssemblies $refs
}finally{
    $env:TEMP=$oldTemp;$env:TMP=$oldTmp
    Remove-Item -LiteralPath $compiler -Recurse -Force
}
if((@($helperPaths|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}) -join ':') -cne $fingerprint){throw 'Symbols helpers changed during compilation; use a fresh process.'}
$global:DqixSymbolsHelperFingerprint=$fingerprint
