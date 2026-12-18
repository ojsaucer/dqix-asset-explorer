$helpers=@('DqixMovieTools.cs','DqixMovieResource.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixBrowserAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPlayerAnimationSampler.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixPortableProject.cs','DqixDecompReference.cs','DqixResearchStore.cs','DqixMonsterRelationshipProvider.cs','DqixBrowserShellModel.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixResearchWorkflow.cs','DqixAreaScenes.cs','DqixAreaModelManifest.cs','DqixMapGeometryExport.cs','DqixExportRules.cs','DqixPreparationFiles.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixCollision.cs','DqixCollisionView.cs','DqixLzDecompressor.cs')
$helpers += @('DqixDurableJson.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs')
$helpers += @('DqixAllFilesBrowser.cs')
$helpers += @('DqixGameplayData.cs')
$helpers += @('DqixWork.cs')
$helpers += @('DqixArchiveExtraction.cs')
$helpers += @('DqixResourceAccess.cs')
if (Get-Variable -Name DqixCompileExtras -ErrorAction SilentlyContinue) { $helpers += $DqixCompileExtras }
$paths=$helpers | ForEach-Object { Join-Path $PSScriptRoot $_ }
$referenced=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','PresentationCore','PresentationFramework','WindowsFormsIntegration','WindowsBase','System.Xaml')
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
                    Add-Type -Path $paths -ReferencedAssemblies $referenced -OutputAssembly $temp -OutputType Library -ErrorAction Stop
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
        Add-Type -Path $paths -ReferencedAssemblies $referenced -ErrorAction Stop
        Write-Host 'compile ok'
        return
    }
    foreach ($reference in $referenced) { if (![IO.Path]::IsPathRooted($reference)) { Add-Type -AssemblyName $reference -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
    Write-Host 'compile ok'
    return
}
Add-Type -Path $paths -ReferencedAssemblies $referenced -ErrorAction Stop
Write-Host 'compile ok'
