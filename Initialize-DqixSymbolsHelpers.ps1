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
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helperPaths=@($helpers|ForEach-Object {Join-Path $PSScriptRoot $_})+@($AdditionalHelperPaths)
$fingerprint=Get-DqixSymbolsHelperFingerprint $helperPaths
if('DqixSymbolLibrary' -as [type]){
    $loaded=Get-Variable -Name DqixSymbolsHelperFingerprint -Scope Global -ErrorAction SilentlyContinue
    if($null -eq $loaded -or $loaded.Value -cne $fingerprint){throw 'Symbols helpers already loaded without matching source fingerprints; use a fresh process.'}
    return
}
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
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
                    Add-Type -Path $uniqueHelperPaths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -ErrorAction Stop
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
        Add-Type -Path $helperPaths -ReferencedAssemblies $refs
    }finally{
        $env:TEMP=$oldTemp;$env:TMP=$oldTmp
        Remove-Item -LiteralPath $compiler -Recurse -Force
    }
}
if((Get-DqixSymbolsHelperFingerprint $helperPaths) -cne $fingerprint){throw 'Symbols helpers changed during compilation; use a fresh process.'}
$global:DqixSymbolsHelperFingerprint=$fingerprint
