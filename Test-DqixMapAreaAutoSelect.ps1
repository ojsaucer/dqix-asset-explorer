<#
.SYNOPSIS
Exercises the "Auto-select 3D map" option, its persisted view preference and the 3D map panel switch.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process. Uses only a tiny immutable fixture:
no native files, manifests, fonts, symbols or the full checkpoint are read or changed.
The option is display-only. It is stored with the existing viewer view preferences and
defaults to off, so a 2D-only selection keeps its current behavior unless the user turns it on.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with powershell -STA.'}
if(!$TestRoot){$TestRoot=Join-Path $PSScriptRoot 'TEST_MAP_AREA_AUTO_SELECT'}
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
Add-Type -Path $paths -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core',
    'System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),
    [Management.Automation.PSObject].Assembly.Location)
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\fixture")
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
$viewer=$null
$mapView=$null
try{
    $fresh=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'A fresh preference store defaults the 3D map option to off' (!$fresh.Dark -and !$fresh.MapAreaAutoSelect -and !$fresh.LastError)
    [void][IO.Directory]::CreateDirectory("$run\preferences")
    $prefPath=Join-Path "$run\preferences" 'viewer-preferences.json'
    [IO.File]::WriteAllText($prefPath,'{"SchemaVersion":1,"DarkMode":true}')
    $legacy=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'An existing two-field preference file still loads and keeps the new option off' ($legacy.Dark -and !$legacy.MapAreaAutoSelect -and !$legacy.LastError)
    $legacy.Save($true)
    $saved=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'Saving a theme keeps an off 3D map option written as false' ($saved.Dark -and !$saved.MapAreaAutoSelect -and !$saved.LastError)
    $saved.Save($true,$true)
    $roundTrip=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'The 3D map option round-trips through a new store instance with the theme' ($roundTrip.Dark -and $roundTrip.MapAreaAutoSelect -and !$roundTrip.LastError)
    $roundTrip.Save($false)
    $themeOnly=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'Saving only the theme preserves the 3D map option' (!$themeOnly.Dark -and $themeOnly.MapAreaAutoSelect)
    [IO.File]::WriteAllText($prefPath,'{"SchemaVersion":2,"DarkMode":true,"MapAreaAutoSelect":true}')
    $wrongSchema=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'An unsupported preference schema fails closed and keeps both options off' (!$wrongSchema.Dark -and !$wrongSchema.MapAreaAutoSelect -and $wrongSchema.LastError)
    [IO.File]::WriteAllText($prefPath,'{"SchemaVersion":1,"DarkMode":true,"MapAreaAutoSelect":"yes"}')
    $badType=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'A non-boolean 3D map option fails closed and keeps both options off' (!$badType.Dark -and !$badType.MapAreaAutoSelect -and $badType.LastError)
    [IO.File]::WriteAllText($prefPath,'{"SchemaVersion":1,"DarkMode":true,"Extra":false}')
    $extraKey=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'An unknown preference field fails closed' (!$extraKey.Dark -and !$extraKey.MapAreaAutoSelect -and $extraKey.LastError)
    $restore=[DqixViewerPreferences]::new("$run\preferences")
    $restore.Save($true,$true)

    $image=[Drawing.Bitmap]::new(3,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $image.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,0))
    $image.SetPixel(1,0,[Drawing.Color]::FromArgb(255,17,99,231))
    $image.SetPixel(2,0,[Drawing.Color]::FromArgb(255,1,2,3))
    try{$image.Save("$run\fixture\native.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
    $pixel=[DqixTextureCatalog]::Read("$run\fixture\native.png")
    $asset=[pscustomobject]@{AssetId='map-auto-fixture';Path='native.png';ThumbnailPath='native.png';SourceTexture='map-auto-fixture';Width='3';Height='1';Category='UI';PixelHash=$pixel.Hash;OccurrenceCount='1'}
    $occurrence=[pscustomobject]@{AssetId='map-auto-fixture';CanonicalPath='native.png';Source='fixture';SourcePath='native.png';SourceSHA256=$pixel.Hash;Kind='tile';SourceTexture='map-auto-fixture';Width='3';Height='1';PixelHash=$pixel.Hash}
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),"$run\fixture",[string[]]@())

    $viewer=[DqixTextureViewer]::new($library,"$run\selections")
    $viewer.SuppressErrorDialogs=$true
    $viewer.AttachMaps([Management.Automation.PSObject[]]@())
    $toggle=$viewer.Controls.Find('AutoSelect3DMap',$true)[0]
    Assert 'The 3D map view exposes the Auto-select 3D map switch' ($null -ne $toggle -and $toggle -is [Windows.Forms.CheckBox])
    Assert 'The remembered 3D map option is applied when the viewer opens' ($toggle.Checked -and $viewer.MapBrowser.AutoSelect3DMap)
    Assert 'The switch has an accessible name and explains its scope' ($toggle.AccessibleName -eq 'Auto-select 3D map' -and $toggle.AccessibleDescription -like '*Remembered*')
    $toggle.Checked=$false
    [Windows.Forms.Application]::DoEvents()
    $afterOff=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'Turning the switch off is remembered without changing the theme' ($toggle.Checked -eq $false -and !$viewer.MapBrowser.AutoSelect3DMap -and !$afterOff.MapAreaAutoSelect -and $afterOff.Dark)
    $toggle.Checked=$true
    [Windows.Forms.Application]::DoEvents()
    $afterOn=[DqixViewerPreferences]::new("$run\preferences")
    Assert 'Turning the switch on is remembered for the next launch' ($toggle.Checked -and $viewer.MapBrowser.AutoSelect3DMap -and $afterOn.MapAreaAutoSelect -and $afterOn.Dark)
    $viewer.MapBrowser.AppendStatus(' Tail.')
    Assert 'The map browser can append the auto-select result to its status line' ($viewer.MapBrowser.StatusText -like '*Tail.*')
    $viewer.Close();$viewer.Dispose();$viewer=$null

    $reopened=[DqixTextureViewer]::new($library,"$run\selections")
    $reopened.SuppressErrorDialogs=$true
    $reopened.AttachMaps([Management.Automation.PSObject[]]@())
    try{
        $reopenedToggle=$reopened.Controls.Find('AutoSelect3DMap',$true)[0]
        Assert 'A new viewer opens with the remembered 3D map option on' ($reopenedToggle.Checked -and $reopened.MapBrowser.AutoSelect3DMap)
    }finally{$reopened.Close();$reopened.Dispose()}

    $mapView=[DqixMapViewPanel]::new($null,$null)
    $panelToggle=$mapView.Controls.Find('AutoSelect3DMap',$true)[0]
    Assert 'A fresh 3D map panel defaults the switch to off' ($null -ne $panelToggle -and !$panelToggle.Checked -and !$mapView.AutoSelectFrom2DMap)
    $seen=$null
    $mapView.add_AutoSelectFrom2DMapChanged({param($value) $script:seen=$value})
    $panelToggle.Checked=$true
    Assert 'Changing the 3D map panel switch reports its state' ($mapView.AutoSelectFrom2DMap -and $seen)
    $script:seen=$null
    Assert 'An empty 3D map panel reports no matching map id instead of guessing' (!$mapView.HasMap('C01') -and !$mapView.SelectMap('C01') -and $mapView.SelectedMapId -eq $null)
    $mapView.ClearSelection('No matching 3D map area for this 2D map.')
    Assert 'Clearing the 3D map panel shows the plain no-match message without an error' ($mapView.StatusLine -ceq 'No matching 3D map area for this 2D map.' -and !$mapView.Ready -and $null -eq $mapView.LastError -and $mapView.SelectedMapId -eq $null)

    [ordered]@{Status='passed';Assertions=$checks.Count;FixtureDirectory=$run;Checks=$checks.ToArray()} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    "$($checks.Count) map-area auto-select assertions passed: $run"
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    throw
}finally{
    if($null -ne $mapView){$mapView.Dispose()}
    if($null -ne $viewer){$viewer.Dispose()}
}
