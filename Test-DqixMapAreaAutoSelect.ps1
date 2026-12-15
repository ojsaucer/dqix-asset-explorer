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
$uiSync=[Windows.Forms.WindowsFormsSynchronizationContext]::new(); [Threading.SynchronizationContext]::SetSynchronizationContext($uiSync)
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\fixture")
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
function Pump([scriptblock]$Ready,[int]$Seconds=30){$clock=[Diagnostics.Stopwatch]::StartNew();while(!(& $Ready)){[Windows.Forms.Application]::DoEvents();[Threading.SynchronizationContext]::SetSynchronizationContext($uiSync);Start-Sleep -Milliseconds 20;if($clock.Elapsed.TotalSeconds -gt $Seconds){throw 'Map-area auto-select wait timed out.'}}}
function HashBytes([byte[]]$Bytes){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
function W16([byte[]]$Bytes,[int]$Offset,[int]$Value){$Bytes[$Offset]=$Value -band 255;$Bytes[$Offset+1]=($Value -shr 8) -band 255}
$viewer=$null
$faultViewer=$null
$mapView=$null
$savedManifest=$env:DQIX_AREA_MODEL_MANIFEST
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

    # A workspace like the one in Jay's report: unpacked map folder and OBG previews exist,
    # but AREA_MODEL_MANIFEST was never made. No code folder carries one either.
    $env:DQIX_AREA_MODEL_MANIFEST=$null
    $faultWs=Join-Path $run 'workspace-no-manifest'
    [void][IO.Directory]::CreateDirectory((Join-Path $faultWs 'UNPACKED\data\data\map'))
    [void][IO.Directory]::CreateDirectory((Join-Path $faultWs 'empty-code'))
    $obgBytes=New-Object byte[] 140
    $obgBytes[0]=2;$obgBytes[1]=1;$obgBytes[3]=0xbd;$obgBytes[4]=3
    W16 $obgBytes 8 0xffff; W16 $obgBytes 10 0x801f; W16 $obgBytes 12 0x03e0
    for($i=0;$i -lt 32;$i++){$obgBytes[40+$i]=0x21;$obgBytes[72+$i]=0x21;$obgBytes[104+$i]=0x12}
    W16 $obgBytes 138 0xc00
    $obgHash=HashBytes $obgBytes
    $mapRows=@()
    foreach($stem in @('C01M0001','O00M0001')){
        [IO.File]::WriteAllBytes((Join-Path $faultWs ($stem+'.obg')),$obgBytes)
        $mapRows+=[pscustomobject]@{Name=($stem+'.obg');Source=('data\pack_lv5\minimap.gp2 > '+$stem+'.obg');SourcePath=($stem+'.obg');SourceSHA256=$obgHash;Width=16;Height=8;TileCount=3;Disposition='inspection-only-test-fixture'}
    }
    $library.ModelOptions=[DqixModelOptions]::new()
    $library.ModelOptions.Workspace=$faultWs
    $library.ModelOptions.CodeDirectory=(Join-Path $faultWs 'empty-code')
    $faultViewer=[DqixTextureViewer]::new($library,(Join-Path $run 'fault\selections'))
    $faultViewer.SuppressErrorDialogs=$true
    $faultViewer.AttachMaps([Management.Automation.PSObject[]]$mapRows)
    try{
        $faultViewer.Show();Pump {$faultViewer.PageReady}
        $faultViewer.NavigateTo('Maps')
        $faultAuto=$faultViewer.Controls.Find('AutoSelect3DMap',$true)[0]
        Assert 'A workspace without a manifest still shows the Auto-select 3D map checkbox, off by default' ($null -ne $faultAuto -and $faultAuto -is [Windows.Forms.CheckBox] -and !$faultAuto.Checked -and !$faultViewer.MapBrowser.AutoSelect3DMap)
        $faultViewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > C01M0001.obg')
        Pump {($faultViewer.MapBrowser.PreviewReady -and $faultViewer.MapBrowser.StatusText -like 'Preview only*') -or $faultViewer.MapBrowser.LastError}
        Assert 'A workspace without AREA_MODEL_MANIFEST still previews the 2D C01 map' ($faultViewer.MapBrowser.PreviewReady -and !$faultViewer.MapBrowser.LastError -and $faultViewer.MapBrowser.CurrentSource -ceq 'data\pack_lv5\minimap.gp2 > C01M0001.obg')
        Assert 'With auto-select off the 3D panel stays unchanged when the manifest is missing' ($null -eq $faultViewer.MapView.SelectedMapId -and $faultViewer.MapView.StatusLine -notlike '*AREA_MODEL_MANIFEST*')
        $faultAuto.Checked=$true
        Pump {$faultViewer.MapView.StatusLine -like 'No 3D map selected:*AREA_MODEL_MANIFEST is missing*' -and $faultViewer.MapBrowser.StatusText -like '*AREA_MODEL_MANIFEST is missing*'}
        $faultMessage=$faultViewer.MapView.StatusLine
        $expectedUnpacked=Join-Path $faultWs 'UNPACKED'
        $expectedOutput=Join-Path $faultWs 'AREA_MODEL_MANIFEST'
        Assert "Auto-select with no manifest explains why no 3D map is selected and what to do [status='$faultMessage']" ($null -eq $faultViewer.MapView.SelectedMapId -and $null -eq $faultViewer.MapView.LastError -and $faultMessage -like 'No 3D map selected:*AREA_MODEL_MANIFEST is missing*' -and $faultMessage.Contains('AREA_MODEL_MANIFEST is missing and could not be built automatically') -and $faultMessage.Contains('"'+$expectedUnpacked+'"') -and $faultMessage.Contains('data\data\map') -and $faultMessage.Contains('Expected manifest folder: "'+$expectedOutput+'"') -and !$faultMessage.Contains('Get-DqixAreaModelManifest.ps1') -and $faultViewer.MapBrowser.StatusText.Contains($faultMessage))
        Assert 'The map browser reports the missing manifest as the link problem' ($faultViewer.MapBrowser.CurrentAreaLinkProblem -like '*AREA_MODEL_MANIFEST is missing*' -and $faultViewer.MapBrowser.CurrentAreaLinkProblem.Contains('could not be built automatically') -and !$faultViewer.MapBrowser.CurrentAreaLinkProblem.Contains('Get-DqixAreaModelManifest.ps1'))
        [void][IO.Directory]::CreateDirectory($expectedOutput)
        [IO.File]::WriteAllText((Join-Path $expectedOutput 'dqix-area-model-manifest-summary.json'),'{"SchemaVersion":1,"Version":"wrong","AssociationBasis":"Declarations only: test"}')
        $faultViewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > O00M0001.obg')
        Pump {$faultViewer.MapBrowser.CurrentSource -ceq 'data\pack_lv5\minimap.gp2 > O00M0001.obg' -and $faultViewer.MapBrowser.PreviewReady -and ($faultViewer.MapBrowser.StatusText -like '*AREA_MODEL_MANIFEST cannot be read*' -or $faultViewer.MapBrowser.LastError)}
        $badMessage=$faultViewer.MapView.StatusLine
        Assert "Auto-select with a broken manifest says it cannot be read and how to replace it [status='$badMessage']" ($null -eq $faultViewer.MapView.SelectedMapId -and $null -eq $faultViewer.MapView.LastError -and $badMessage -like 'No 3D map selected:*' -and $badMessage -like '*AREA_MODEL_MANIFEST cannot be read*' -and $badMessage.Contains('could not build a usable manifest automatically') -and $badMessage.Contains('Expected manifest folder: "'+$expectedOutput+'"') -and !$badMessage.Contains('Get-DqixAreaModelManifest.ps1') -and $faultViewer.MapBrowser.StatusText.Contains($badMessage))
    }finally{$faultViewer.Close();$faultViewer.Dispose();$faultViewer=$null}

    [ordered]@{Status='passed';Assertions=$checks.Count;FixtureDirectory=$run;Checks=$checks.ToArray()} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    "$($checks.Count) map-area auto-select assertions passed: $run"
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    throw
}finally{
    $env:DQIX_AREA_MODEL_MANIFEST=$savedManifest
    if($null -ne $faultViewer){$faultViewer.Dispose()}
    if($null -ne $mapView){$mapView.Dispose()}
    if($null -ne $viewer){$viewer.Dispose()}
}
