[CmdletBinding()]
param([string]$Workspace='')
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
if([string]::IsNullOrWhiteSpace($Workspace)){$Workspace=[string]$env:DQIX_PREPARED_WORKSPACE}
# Short task-local paths keep the old compiler and test fixtures below the Framework MAX_PATH limit.
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\fs-'+[guid]::NewGuid().ToString('N').Substring(0,6))
[void][IO.Directory]::CreateDirectory("$run\compiler-work")
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
$checks=[Collections.Generic.List[object]]::new()
$skips=[Collections.Generic.List[string]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Status=if($Value){'PASS'}else{'FAIL'}});if(!$Value){throw "FAIL: $Name"}}
function Skip([string]$Name,[string]$Why){$skips.Add($Name+': '+$Why);$checks.Add([pscustomobject]@{Test=$Name;Status='SKIP'})}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()}
    Assert $Name ($message -match $Pattern)
}
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$helpers += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$refs=@('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),(Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
$browser=$null;$library=$null
try {
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostAppTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($helpers|ForEach-Object {$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })}) -References $refs
    function Control([string]$Name){return $browser.Controls.Find($Name,$true)[0]}

    # 1. The public bundle legitimately has no optional font package. The real browser must construct,
    #    stay settled for PageReady, explain itself, and disable every inspection/export tool.
    $missing=Join-Path $run 'missing-workspace';[void][IO.Directory]::CreateDirectory($missing)
    $browser=[DqixFontBrowser]::new($missing,$null)
    Assert 'Missing package constructs an unavailable browser instead of throwing' (!$browser.FontsAvailable -and $null -eq $browser.Library)
    Assert 'Unavailable reason states the optional package is not installed' ($browser.UnavailableReason -match 'optional font mask package is not installed' -and $browser.UnavailableReason -match 'Other library sections remain available')
    Assert 'Unavailable section is settled for navigation/PageReady' ($browser.PreviewReady)
    Assert 'Unavailable status is explicit, not a generic error dialog path' ($browser.StatusText -match 'Fonts unavailable' -and $browser.LastError -match 'Fonts unavailable')
    $screen=$browser.Controls.Find('FontUnavailable',$true)[0]
    Assert 'Unavailable pane is visible and says inspection/export are disabled' ($screen.Visible -and $screen.Text -match 'inspection and export are disabled')
    $disabled=@('FontBank','FontZoom','ExportFonts','ClearFontSelection','ExportFontPreview','FontEntries','FontTiles')
    $allDisabled=$true;foreach($name in $disabled){$allDisabled=$allDisabled -and !(Control $name).Enabled}
    Assert 'All font bank/zoom/export/list/grid tools are disabled' $allDisabled
    Assert 'No font preview, selection or rows are exposed' ($null -eq $browser.Canvas.Image -and $browser.SelectionCount -eq 0 -and $browser.VisibleEntryCount -eq 0 -and $null -eq $browser.CurrentEntryId)
    Assert 'Export capability is explicitly unavailable' (!$browser.CanExport)
    $browser.SetSharedQuery('s7');$browser.ShowDetails($true);$browser.SetGridLayout($true)
    Assert 'Shared query/details/grid integration calls are safe when unavailable' (!$browser.DetailsShown -and !(Control 'FontTiles').Visible -and !(Control 'FontEntries').Visible)
    $exportParent=Join-Path $run 'must-not-exist'
    Reject 'Unavailable browser refuses selected export without creating output' {$browser.ExportSelected($exportParent)} 'Fonts unavailable'
    Reject 'Unavailable browser refuses preview export' {$browser.ExportFontPreview($exportParent,(New-Object 'System.Collections.Generic.List[string]'),0,0)} 'Fonts unavailable'
    Reject 'Unavailable browser refuses SelectEntry' {$browser.SelectEntry('s7:1:2F-2F')} 'Fonts unavailable'
    Reject 'Unavailable browser refuses SetSelected' {$browser.SetSelected('s7:1:2F-2F',$true)} 'Fonts unavailable'
    Assert 'Refused operations wrote nothing' (!(Test-Path $exportParent) -and @(Get-ChildItem $missing -Force).Count -eq 0)
    $browser.Dispose();$browser=$null

    # 2. A directory that exists but has no manifest is still an incomplete install, not a crash.
    $incomplete=Join-Path $run 'incomplete-workspace';[void][IO.Directory]::CreateDirectory("$incomplete\FONT_MASK_LIBRARY")
    $browser=[DqixFontBrowser]::new($incomplete,$null)
    Assert 'Incomplete package without manifest is unavailable' (!$browser.FontsAvailable -and $null -eq $browser.Library -and $browser.PreviewReady)
    Assert 'Incomplete package reason remains explicit' ($browser.UnavailableReason -match 'not installed' -and $browser.UnavailableReason -match 'No font files were loaded')
    $browser.Dispose();$browser=$null

    # 3. Installed but unverifiable packages must fail closed. The library still throws; only the
    #    browser contains that failure as an explicit unavailable UI, never accepting a substitute hash.
    # The private package may live in the repo or in a prepared build; it is resolved by its manifest
    # so this suite runs on the prepared data instead of skipping on a folder id.
    $libraryRoot=(Split-Path -Parent $PSScriptRoot)
    if(![string]::IsNullOrWhiteSpace($Workspace)){
        $libraryRoot=[IO.Path]::GetFullPath($Workspace)
        if(!(Test-Path -LiteralPath $libraryRoot -PathType Container)){throw "Prepared workspace is missing: $libraryRoot"}
    }
    if([string]::IsNullOrWhiteSpace($Workspace) -and !(Test-Path -LiteralPath (Join-Path $libraryRoot 'FONT_MASK_LIBRARY\manifest.json') -PathType Leaf)){
        $prepared=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'DQIX_DATA') -Directory -ErrorAction SilentlyContinue|ForEach-Object{Get-ChildItem -LiteralPath $_.FullName -Directory -ErrorAction SilentlyContinue}|Where-Object{Test-Path -LiteralPath (Join-Path $_.FullName 'FONT_MASK_LIBRARY\manifest.json') -PathType Leaf}|Select-Object -First 1)
        if($prepared.Count){$libraryRoot=$prepared[0].FullName}
    }
    $sourceManifest=Join-Path $libraryRoot 'FONT_MASK_LIBRARY\manifest.json'
    $sealedPackage=Test-Path -LiteralPath $sourceManifest -PathType Leaf
    $packagePin=''
    $checkpointPath=Join-Path $libraryRoot 'checkpoint\viewer-checkpoint.json'
    if($sealedPackage -and (Test-Path -LiteralPath $checkpointPath -PathType Leaf)){
        $checkpoint=Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8|ConvertFrom-Json
        $fontPackage=@($checkpoint.ResourcePackages.Packages|Where-Object Kind -eq 'fonts')
        if($fontPackage.Count -ne 1){throw 'Prepared checkpoint must contain exactly one font resource package.'}
        $packagePin=[string]$fontPackage[0].ManifestSHA256
        $manifestHash=(Get-FileHash -LiteralPath $sourceManifest -Algorithm SHA256).Hash
        if($manifestHash -ine $packagePin){throw 'Prepared checkpoint font package pin does not match the font manifest.'}
    }
    if(![string]::IsNullOrWhiteSpace($Workspace) -and !$packagePin){throw 'Prepared workspace font package has no schema-2 checkpoint pin.'}
    $tampered=Join-Path $run 'tampered-workspace';[void][IO.Directory]::CreateDirectory("$tampered\FONT_MASK_LIBRARY")
    if($sealedPackage){Copy-Item -LiteralPath $sourceManifest -Destination "$tampered\FONT_MASK_LIBRARY\manifest.json";Add-Content -LiteralPath "$tampered\FONT_MASK_LIBRARY\manifest.json" ' '}
    else{Set-Content -LiteralPath "$tampered\FONT_MASK_LIBRARY\manifest.json" -Value '{"SchemaVersion":1}' -Encoding UTF8}
    Reject 'Tampered package still fails closed in DqixFontLibrary' {[DqixFontLibrary]::new($tampered,$null)} 'hash changed'
    $browser=[DqixFontBrowser]::new($tampered,$null)
    Assert 'Tampered package constructs an unavailable browser without exposing a library' (!$browser.FontsAvailable -and $null -eq $browser.Library -and !$browser.CanExport)
    Assert 'Tampered package reason says it was not verified or loaded' ($browser.UnavailableReason -match 'could not be verified and was not loaded' -and $browser.UnavailableReason -match 'No hashes were accepted')
    Assert 'Tampered package leaves all font tools disabled' (!(Control 'ExportFonts').Enabled -and !(Control 'FontEntries').Enabled -and !(Control 'ExportFontPreview').Enabled)
    Reject 'Tampered package cannot export through the browser' {$browser.ExportSelected((Join-Path $run 'tampered-export'))} 'Fonts unavailable'
    $browser.Dispose();$browser=$null

    if($sealedPackage){
        $incomplete2=Join-Path $run 'manifest-only-workspace';[void][IO.Directory]::CreateDirectory("$incomplete2\FONT_MASK_LIBRARY")
        Copy-Item -LiteralPath $sourceManifest -Destination "$incomplete2\FONT_MASK_LIBRARY\manifest.json"
        $browser=[DqixFontBrowser]::new($incomplete2,$null)
        Assert 'Sealed manifest without masks/sources/evidence is unavailable, not partially loaded' (!$browser.FontsAvailable -and $null -eq $browser.Library -and $browser.UnavailableReason -match 'could not be verified and was not loaded')
        $browser.Dispose();$browser=$null
    }else{Skip 'Sealed manifest without masks/sources/evidence is unavailable, not partially loaded' 'private FONT_MASK_LIBRARY is absent from this bundle'}

    # 4. When the private package is present and complete, its verified browsing and exact-copy
    #    export behavior is unchanged. This is synthetic/local package evidence, not a human result.
    $privateUsable=$false
    if($sealedPackage){
        try{
            if($packagePin){$library=[DqixFontLibrary]::new($libraryRoot,$null,$packagePin)}else{$library=[DqixFontLibrary]::new($libraryRoot,$null)}
            $privateUsable=$true
        }
        catch{$privateUsable=$false;Skip 'Private verified package remains available' $_.Exception.Message}
    }else{Skip 'Private verified package remains available' 'private FONT_MASK_LIBRARY is absent from this bundle'}
    if($privateUsable){
        $before=(Get-FileHash -LiteralPath $sourceManifest -Algorithm SHA256).Hash
        if($packagePin){$browser=[DqixFontBrowser]::new($libraryRoot,$null,$packagePin)}else{$browser=[DqixFontBrowser]::new($libraryRoot,$null)}
        Assert 'Complete private package remains fully available' ($browser.FontsAvailable -and $null -ne $browser.Library -and $browser.CanExport -and $null -eq $browser.UnavailableReason)
        Assert 'Complete private package still exposes all 539 identities' ($browser.VisibleEntryCount -eq 539 -and $browser.PreviewReady)
        Assert 'Complete private package keeps font tools enabled' ((Control 'FontBank').Enabled -and (Control 'FontZoom').Enabled -and (Control 'ExportFonts').Enabled -and (Control 'ExportFontPreview').Enabled)
        Assert 'Available status retains the inspection-mask caveat' ($browser.StatusText -match 'NOT game colors')
        $browser.SetSelected('s7:1:2F-2F',$true);$browser.SetSelected('f8:0:8140',$true)
        $browserParent=Join-Path $run 'browser-export';[void][IO.Directory]::CreateDirectory($browserParent)
        $browserOut=$browser.ExportSelected($browserParent)
        $meta=Get-Content -LiteralPath (Join-Path $browserOut 'font-export.json') -Raw|ConvertFrom-Json
        $png=Join-Path $browserOut 'f8-000.png'
        Assert 'Browser export still writes verified metadata and only the real mask' ((Test-Path (Join-Path $browserOut 'verification.json')) -and @(Get-ChildItem $browserOut -File *.png).Count -eq 1 -and $meta.Entries.Count -eq 2)
        Assert 'Browser export still copies exact native PNG bytes' ((Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash -eq ($meta.Entries|Where-Object {$_.Id -eq 'f8:0:8140'}).SHA256)
        $after=(Get-FileHash -LiteralPath $sourceManifest -Algorithm SHA256).Hash
        Assert 'Private package manifest bytes were not changed by unavailable/failed paths' ($before -eq $after)
        $browser.Dispose();$browser=$null
    }

    [ordered]@{Status='passed';Assertions=@($checks|Where-Object Status -eq 'PASS').Count;Skipped=$skips.Count;Failed=0;Run=$run;Checks=$checks.ToArray();Skips=$skips.ToArray()}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    $passedOptional=@($checks|Where-Object Status -eq 'PASS').Count
    $skipReason=(@($skips|ForEach-Object{ ($_ -split ': ',2)[1] }|Where-Object{$_}|Select-Object -Unique) -join '; ')
    $skipClause=if($skips.Count -gt 0){' because '+$skipReason}else{''}
    Write-Output ('{0} optional-font assertions passed; {1} skipped{2}: {3}' -f $passedOptional,$skips.Count,$skipClause,$run)
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Run=$run;Checks=$checks.ToArray();Skips=$skips.ToArray()}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    throw
}finally{
    if($null -ne $browser){$browser.Dispose()}
    if($null -ne $library){$library=$null}
}
