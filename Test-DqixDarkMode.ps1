<#
.SYNOPSIS
Exercises the display-theme toggle, its remembered preference store and its isolation guarantees.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process. Uses only a tiny immutable fixture:
no native files, manifests, fonts, symbols or the full checkpoint are read or changed.
The dark theme is display-only; this test proves it never touches native PNG bytes and
never persists into protected/manifest trees.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with powershell -STA.'}
if(!$TestRoot){$TestRoot=Join-Path $PSScriptRoot 'TEST_DARK_MODE'}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$paths=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs',
    'DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs',
    'DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs',
    'DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs',
    'DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$paths += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$paths += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$refs=@('System.Drawing','System.Windows.Forms','System.Core',
    'System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),
    [Management.Automation.PSObject].Assembly.Location)
$cacheDirectory=$env:DQIX_COMPILE_CACHE
if(![String]::IsNullOrWhiteSpace($cacheDirectory)){
    $fingerprint=(@($paths|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}) -join ':')
    $sha=[Security.Cryptography.SHA256]::Create()
    $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint+"`n"+($refs -join "`n"))))).Replace('-','').ToLowerInvariant()
    $sha.Dispose()
    [void][IO.Directory]::CreateDirectory($cacheDirectory)
    $dll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.dll')
    if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
        $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompilePaths_'+$key.Substring(0,24)))
        $owned=$false
        try{
            try{$owned=$mutex.WaitOne(180000)}catch [Threading.AbandonedMutexException]{$owned=$true}
            if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
                $tempDll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.'+$PID+'.'+[guid]::NewGuid().ToString('N')+'.tmp.dll')
                try{
                    Add-Type -Path $paths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -ErrorAction Stop
                    [IO.File]::Move($tempDll,$dll)
                }finally{
                    if(Test-Path -LiteralPath $tempDll){Remove-Item -LiteralPath $tempDll -Force -ErrorAction SilentlyContinue}
                }
            }
        }finally{
            if($owned){try{$mutex.ReleaseMutex()}catch{}}
            $mutex.Dispose()
        }
    }
    foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
}else{
    Add-Type -Path $paths -ReferencedAssemblies $refs
}
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\fixture")
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
$viewer=$null
$areaBrowser=$null
$associations=$null
$modelBrowser=$null
$wiredArea=$null
try{
    $image=[Drawing.Bitmap]::new(3,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $image.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,0))
    $image.SetPixel(1,0,[Drawing.Color]::FromArgb(255,17,99,231))
    $image.SetPixel(2,0,[Drawing.Color]::FromArgb(255,1,2,3))
    try{$image.Save("$run\fixture\native.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
    $pngHash=(Get-FileHash -LiteralPath "$run\fixture\native.png" -Algorithm SHA256).Hash
    $pixel=[DqixTextureCatalog]::Read("$run\fixture\native.png")
    $asset=[pscustomobject]@{AssetId='dark-fixture';Path='native.png';ThumbnailPath='native.png';SourceTexture='dark-fixture';Width='3';Height='1';Category='UI';PixelHash=$pixel.Hash;OccurrenceCount='1'}
    $occurrence=[pscustomobject]@{AssetId='dark-fixture';CanonicalPath='native.png';Source='fixture';SourcePath='native.png';SourceSHA256=$pixel.Hash;Kind='tile';SourceTexture='dark-fixture';Width='3';Height='1';PixelHash=$pixel.Hash}
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),"$run\fixture",[string[]]@())

    $fresh=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'A fresh preference store defaults to the light theme' (!$fresh.Dark -and !$fresh.LastError)
    Assert 'The preference store is a dedicated sibling directory' ($fresh.StoreDirectory -eq (Join-Path $run 'preferences'))
    $fresh.Save($true)
    Assert 'A saved dark choice round-trips through a new store instance' (([DqixViewerPreferences]::new("$run\preferences")).Dark)
    Assert 'Rejecting a protected source/library tree keeps the store off-limits' (
        (Test-Path -LiteralPath "$run\preferences") -and
        $(try{[DqixViewerPreferences]::new((Join-Path $run 'TEXTURE_FIXTURE'))|Out-Null;$false}catch{$true}))
    $badJson=Join-Path "$run\preferences" 'viewer-preferences.json'
    [IO.File]::WriteAllText($badJson,'{invalid')
    $corrupt=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'A malformed preference file fails closed without throwing' (!$corrupt.Dark -and $corrupt.LastError)
    [IO.File]::WriteAllText($badJson,'{"SchemaVersion":2,"DarkMode":true}')
    $wrongSchema=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'An unsupported preference schema fails closed' (!$wrongSchema.Dark -and $wrongSchema.LastError)
    $restore=[DqixViewerPreferences]::new("$run\preferences")
    $restore.Save($true)

    $viewer=[DqixTextureViewer]::new($library,"$run\selections")
    $viewer.SuppressErrorDialogs=$true
    $toggle=$viewer.Controls.Find('DarkMode',$true)[0]
    Assert 'The viewer exposes the Dark mode toggle' ($null -ne $toggle -and $toggle -is [Windows.Forms.CheckBox])
    Assert 'The remembered choice is applied when the viewer opens' ($toggle.Checked -and $viewer.BackColor -eq [Drawing.Color]::FromArgb(32,34,40))
    $search=$viewer.Controls.Find('Search',$true)[0]
    Assert 'Dark mode recolors the shared chrome' ($search.BackColor -eq [Drawing.Color]::FromArgb(38,41,47))
    foreach($name in @('Textures','SpriteResults')){
        Assert "Dark mode recolors the $name results grid without touching its thumbnail column" (
            $viewer.Controls.Find($name,$true)[0].DefaultCellStyle.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and
            $viewer.Controls.Find($name,$true)[0].Columns['Thumbnail'].DefaultCellStyle.BackColor.IsEmpty)
    }
    $nativeField=$viewer.GetType().GetField('nativeCanvas',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer)
    Assert 'The 2D preview canvas keeps its own inspection background in dark mode' ($nativeField.BackColor -eq [Drawing.Color]::FromArgb(45,48,54))

    $toggle.Checked=$false
    [Windows.Forms.Application]::DoEvents()
    Assert 'Clearing the toggle restores the default light chrome' ($viewer.BackColor -eq [System.Drawing.SystemColors]::Control -and $search.BackColor -eq [System.Drawing.SystemColors]::Window)
    Assert 'The light choice is remembered for the next launch' (!(([DqixViewerPreferences]::new("$run\preferences")).Dark))
    $toggle.Checked=$true
    [Windows.Forms.Application]::DoEvents()
    Assert 'Re-enabling dark mode is remembered again' (([DqixViewerPreferences]::new("$run\preferences")).Dark)
    $viewer.NavigateTo('Maps')
    $viewer.NavigateTo('Textures')
    Assert 'The theme survives section switches' ($viewer.BackColor -eq [Drawing.Color]::FromArgb(32,34,40) -and $toggle.Checked)
    Assert 'Display theming never changes native PNG bytes' ((Get-FileHash -LiteralPath "$run\fixture\native.png" -Algorithm SHA256).Hash -ceq $pngHash)

    function Find-Control([Windows.Forms.Control]$Root,[Type]$Kind){
        foreach($control in $Root.Controls){
            if($Kind.IsInstanceOfType($control)){return $control}
            $nested=Find-Control $control $Kind
            if($null -ne $nested){return $nested}
        }
        return $null
    }
    $areaRoot=Join-Path $run 'area-empty'
    [void][IO.Directory]::CreateDirectory("$areaRoot\workspace")
    [void][IO.Directory]::CreateDirectory("$areaRoot\output")
    $areaOptions=[DqixModelOptions]::new();$areaOptions.Workspace="$areaRoot\workspace";$areaOptions.CacheDirectory="$areaRoot\output\cache"
    $areaBrowser=[DqixAreaBrowser]::new($areaOptions)
    $associations=[DqixAreaAssociationsForm]::new("$areaRoot\workspace","$areaRoot\output",'')
    $areaSearch=$areaBrowser.Controls.Find('AreaSearch',$true)[0]
    $areaCombo=$areaBrowser.Controls.Find('AreaName',$true)[0]
    $areaOpen=$areaBrowser.Controls.Find('LoadArea',$true)[0]
    $areaGallery=$areaBrowser.Controls.Find('AreaThumbnails',$true)[0]
    $areaSplit=Find-Control $areaBrowser ([Windows.Forms.SplitContainer])
    $areaStatus=$areaBrowser.GetType().GetField('status',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($areaBrowser)
    $areaSurface=$areaBrowser.GetType().GetField('surface',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($areaBrowser)
    $assocDetails=$associations.Controls.Find('AssociationDetails',$true)[0]
    $assocCombo=$associations.Controls.Find('AssociationArea',$true)[0]
    $assocModels=$associations.Controls.Find('AssociationModels',$true)[0]
    $assocRetry=$associations.Controls.Find('ReloadAssociations',$true)[0]
    $assocStatus=$associations.GetType().GetField('status',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($associations)

    Assert 'A fresh area browser defaults to the light theme' (
        !$areaBrowser.DarkMode -and $areaBrowser.BackColor -eq [Drawing.SystemColors]::Control -and
        $areaSearch.BackColor -eq [Drawing.SystemColors]::Window -and $areaOpen.UseVisualStyleBackColor)
    Assert 'A fresh area associations form defaults to the light theme' (
        !$associations.DarkMode -and $associations.BackColor -eq [Drawing.SystemColors]::Control)
    $areaBrowser.DarkMode=$true
    Assert 'Dark mode recolors the area browser window, labels and split surface' (
        $areaBrowser.BackColor -eq [Drawing.Color]::FromArgb(32,34,40) -and
        $areaBrowser.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $areaStatus.BackColor -eq [Drawing.Color]::Transparent -and
        $areaStatus.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $areaSplit.BackColor -eq [Drawing.Color]::FromArgb(32,34,40))
    Assert 'Dark mode recolors area text fields' (
        $areaSearch.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and
        $areaSearch.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $areaSearch.BorderStyle -eq [Windows.Forms.BorderStyle]::FixedSingle)
    Assert 'Dark mode flattens and recolors area combo boxes' (
        $areaCombo.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and
        $areaCombo.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $areaCombo.FlatStyle -eq [Windows.Forms.FlatStyle]::Flat)
    Assert 'Dark mode gives area buttons a flat surface with themed states' (
        $areaOpen.BackColor -eq [Drawing.Color]::FromArgb(52,56,64) -and
        $areaOpen.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $areaOpen.FlatStyle -eq [Windows.Forms.FlatStyle]::Flat -and !$areaOpen.UseVisualStyleBackColor -and
        $areaOpen.FlatAppearance.BorderColor -eq [Drawing.Color]::FromArgb(80,86,96) -and
        $areaOpen.FlatAppearance.MouseOverBackColor -eq [Drawing.Color]::FromArgb(70,76,86) -and
        $areaOpen.FlatAppearance.MouseDownBackColor -eq [Drawing.Color]::FromArgb(90,100,115))
    Assert 'Dark mode recolors the area gallery field without touching its canvas' (
        $areaGallery.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and
        $areaGallery.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $areaSurface.BackColor -eq [Drawing.Color]::FromArgb(28,32,42))
    $associations.DarkMode=$true
    Assert 'Dark mode recolors the area associations window, labels and text' (
        $associations.BackColor -eq [Drawing.Color]::FromArgb(32,34,40) -and
        $associations.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $assocStatus.BackColor -eq [Drawing.Color]::Transparent -and
        $assocStatus.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $assocDetails.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and
        $assocDetails.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $assocCombo.FlatStyle -eq [Windows.Forms.FlatStyle]::Flat -and
        $assocCombo.BackColor -eq [Drawing.Color]::FromArgb(38,41,47))
    Assert 'Dark mode recolors the area associations model list' (
        $assocModels.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and
        $assocModels.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236))
    Assert 'Dark mode gives area association buttons a flat surface with themed states' (
        $assocRetry.BackColor -eq [Drawing.Color]::FromArgb(52,56,64) -and
        $assocRetry.ForeColor -eq [Drawing.Color]::FromArgb(230,232,236) -and
        $assocRetry.FlatStyle -eq [Windows.Forms.FlatStyle]::Flat -and !$assocRetry.UseVisualStyleBackColor -and
        $assocRetry.FlatAppearance.BorderColor -eq [Drawing.Color]::FromArgb(80,86,96))
    $modelRoot=Join-Path $run 'model-empty'
    [void][IO.Directory]::CreateDirectory($modelRoot)
    $modelOptions=[DqixModelOptions]::new();$modelOptions.Workspace=$modelRoot;$modelOptions.CacheDirectory=(Join-Path $modelRoot 'cache')
    # The constructor requires a converter file. This suite tests theming only, so it names a placeholder;
    # no conversion runs, and VerifyCode (which hashes the real build) is never reached here.
    $placeholderTool=Join-Path $run 'apicula.exe';[IO.File]::WriteAllText($placeholderTool,'placeholder')
    $modelOptions.ConverterPath=$placeholderTool
    foreach($helper in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){
        $modelOptions.HelperHashes.Add($helper,(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $helper) -Algorithm SHA256).Hash)
    }
    $modelBrowser=[DqixModelBrowser]::new($library,$modelOptions)
    $modelBrowser.DarkMode=$true
    $wiredArea=$modelBrowser.CreateAreaBrowser()
    Assert 'The model browser forwards dark mode to a new area window' (
        $wiredArea.DarkMode -and $wiredArea.BackColor -eq [Drawing.Color]::FromArgb(32,34,40))
    Assert 'The area dark palette matches the main viewer window and field colors' (
        $areaBrowser.BackColor -eq $viewer.BackColor -and $areaSearch.BackColor -eq $search.BackColor)
    $areaBrowser.DarkMode=$false
    Assert 'Clearing area browser dark mode restores its light defaults' (
        !$areaBrowser.DarkMode -and $areaBrowser.BackColor -eq [Drawing.SystemColors]::Control -and
        $areaSearch.BackColor -eq [Drawing.SystemColors]::Window -and
        $areaCombo.BackColor -eq [Drawing.SystemColors]::Window -and
        $areaCombo.FlatStyle -eq [Windows.Forms.FlatStyle]::Standard -and
        $areaGallery.BackColor -eq [Drawing.SystemColors]::Window -and
        $areaOpen.BackColor -eq [Drawing.SystemColors]::Control -and
        $areaOpen.FlatStyle -eq [Windows.Forms.FlatStyle]::Standard -and $areaOpen.UseVisualStyleBackColor -and
        $areaOpen.FlatAppearance.BorderColor -eq [Drawing.Color]::Empty)
    $associations.DarkMode=$false
    Assert 'Clearing area associations dark mode restores its light defaults' (
        !$associations.DarkMode -and $associations.BackColor -eq [Drawing.SystemColors]::Control -and
        $assocDetails.BackColor -eq [Drawing.SystemColors]::Window -and
        $assocModels.BackColor -eq [Drawing.SystemColors]::Window -and
        $assocRetry.BackColor -eq [Drawing.SystemColors]::Control -and
        $assocRetry.FlatStyle -eq [Windows.Forms.FlatStyle]::Standard -and $assocRetry.UseVisualStyleBackColor -and
        $assocRetry.FlatAppearance.BorderColor -eq [Drawing.Color]::Empty)
    Assert 'The area viewport keeps its inspection canvas after a theme round trip' ($areaSurface.BackColor -eq [Drawing.Color]::FromArgb(28,32,42))
    Assert 'Theming area windows writes no files in the empty workspace' (
        @(Get-ChildItem -LiteralPath $areaRoot -Recurse -File).Count -eq 0)

    [ordered]@{Status='passed';Assertions=$checks.Count;FixtureDirectory=$run;NativePNGsChanged=$false;Checks=$checks.ToArray()} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    "$($checks.Count) dark-mode assertions passed: $run"
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    throw
}finally{
    if($null -ne $wiredArea){$wiredArea.Dispose()}
    if($null -ne $modelBrowser){$modelBrowser.Dispose()}
    if($null -ne $associations){$associations.Dispose()}
    if($null -ne $areaBrowser){$areaBrowser.Dispose()}
    if($null -ne $viewer){$viewer.Dispose()}
}
