[CmdletBinding()]
param([switch]$OwnedUi,[switch]$HiddenControls)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'fonts'
[void][IO.Directory]::CreateDirectory("$run\compiler-work")
[void][IO.Directory]::CreateDirectory("$run\exports")
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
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
$library=$null;$viewer=$null
try {
    if($OwnedUi -or $HiddenControls){
        $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath "$PSScriptRoot\TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json" -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
        $library=$startup.Library
    }else{. "$PSScriptRoot\DqixHostCompile.ps1"; Add-DqixHostAppTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($helpers|ForEach-Object {$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })}) -References $refs}
    $fonts=[DqixFontLibrary]::new($PSScriptRoot,$library)
    Assert 'Sealed persistent package is independent of session paths' ((Get-Content "$PSScriptRoot\FONT_MASK_LIBRARY\manifest.json" -Raw) -notmatch '\\.copilot|session-state')
    Assert '539 separate identities, 537 masks, two metadata-only, 127 spacing records' ($fonts.ById.Count -eq 539 -and @($fonts.Manifest.Entries|Where-Object MetadataOnly).Count -eq 2 -and @(Get-ChildItem "$PSScriptRoot\FONT_MASK_LIBRARY\masks" -File *.png).Count -eq 537 -and $fonts.Manifest.Spacing.Count -eq 127)
    Assert 'Duplicate raw keys remain separate native identities' ($fonts.ById.ContainsKey('s7:72:3C-2C-3E') -and $fonts.ById.ContainsKey('s7:102:3C-2C-3E') -and $fonts.ById.ContainsKey('me:75:3C-2C-3E') -and $fonts.ById.ContainsKey('me:104:3C-2C-3E'))
    Assert '180 verified literal ASCII input labels, not invented glyph Unicode' (@($fonts.Manifest.Entries|Where-Object {$_.Label.StartsWith('Verified ASCII input:')}).Count -eq 180 -and @($fonts.Manifest.Entries|Where-Object {$_.Bank -eq 'f8' -and $_.Meaning['InputUnicode']}).Count -eq 0)
    $pixels=0
    foreach($entry in $fonts.Manifest.Entries){
        $image=$fonts.ReadNative($entry.Id)
        if($entry.MetadataOnly){Assert "$($entry.Id) has no fake PNG" ($null -eq $image -and $entry.Png -eq '');continue}
        try{
            Assert "$($entry.Id) native dimensions" ($image.Width -eq $entry.Width -and $image.Height -eq $entry.Height)
            for($y=0;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
                $p=$image.GetPixel($x,$y);if(!(($p.A -eq 255 -and $p.R -eq 255 -and $p.G -eq 255 -and $p.B -eq 255) -or ($p.A -eq 0 -and $p.R -eq 0 -and $p.G -eq 0 -and $p.B -eq 0))){throw "Non-mask RGBA in $($entry.Id)"};$pixels++
            }}
        }finally{$image.Dispose()}
    }
    Assert 'All 32428 pixels obey exact white/transparent-black contract' ($pixels -eq 32428)
    $headlessBrowser=[DqixFontBrowser]::new($PSScriptRoot,$library)
    try{
        $zoomControl=$headlessBrowser.Controls.Find('FontZoom',$true)[0]
        foreach($zoomValue in $zoomControl.Items){$zoomControl.SelectedItem=$zoomValue;Assert "Offered display zoom $zoomValue obeys existing nearest-neighbor canvas contract" ($headlessBrowser.Canvas.Zoom -eq $zoomValue -and $zoomValue -le 8)}
        $headlessBrowser.SelectEntry('s7:1:2F-2F')
        Assert 'Headless metadata-only inspection is explicit and image-free' ($headlessBrowser.PreviewReady -and $null -eq $headlessBrowser.Canvas.Image -and $headlessBrowser.StatusText.Contains('Metadata only'))
    }finally{$headlessBrowser.Dispose()}
    $ids=[string[]]@('s7:1:2F-2F','s7:72:3C-2C-3E','s7:102:3C-2C-3E','me:1:2F-2F','f8:0:8140')
    $out=$fonts.Export($ids,"$run\exports")
    $metadata=Get-Content "$out\font-export.json" -Raw|ConvertFrom-Json
    Assert 'Mixed export includes separate duplicate identities, blank mask, zero-width metadata and all relevant spacing' ($metadata.Entries.Count -eq 5 -and $metadata.Spacing.Count -eq 127 -and @(Get-ChildItem $out -File *.png).Count -eq 3 -and !(Test-Path "$out\INCOMPLETE.txt"))
    foreach($entry in $metadata.Entries){if(!$entry.MetadataOnly){Assert "Exact PNG bytes exported for $($entry.Id)" ((Get-FileHash "$out\$($entry.Bank)-$('{0:D3}' -f $entry.Index).png").Hash -eq $entry.SHA256)}}
    $only=$fonts.Export([string[]]@('s7:1:2F-2F'),"$run\exports")
    Assert 'Metadata-only export is explicit, successful and image-free' (@(Get-ChildItem $only -File *.png).Count -eq 0 -and (Get-Content "$only\font-export.json" -Raw).Contains('"MetadataOnly":true'))
    foreach($parent in @($PSScriptRoot,"$PSScriptRoot\UNPACKED","$PSScriptRoot\FONT_MASK_LIBRARY","$PSScriptRoot\TEXTURE_LIBRARY","$PSScriptRoot\VIEWER_USER_DATA")){
        Reject "Protected destination $parent" {$fonts.Export($ids,$parent)} 'protected inputs'
    }
    Reject 'Existing export cannot be reused' {$fonts.Export($ids,$out)} 'Existing export'
    Reject 'Unknown entry cannot export' {$fonts.Export([string[]]@('invented'),"$run\exports")} 'Unknown font entry'
    Reject 'Duplicate picks cannot export' {$fonts.Export([string[]]@($ids[0],$ids[0]),"$run\exports")} 'Duplicate font selection'
    # Mutate an isolated package copy, never production/native inputs.
    $fixture="$run\fixture";[void][IO.Directory]::CreateDirectory($fixture)
    Copy-Item "$PSScriptRoot\FONT_MASK_LIBRARY" $fixture -Recurse
    foreach($source in $fonts.Manifest.Sources){
        $target=Join-Path $fixture $source.Path
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item (Join-Path $PSScriptRoot $source.Path) $target
    }
    $fixtureFonts=[DqixFontLibrary]::new($fixture,$null)
    $staleMask="$fixture\FONT_MASK_LIBRARY\masks\f8-000.png"
    [IO.File]::WriteAllBytes($staleMask,[byte[]]@(0,1,2))
    Reject 'Changed PNG cannot preview' {$fixtureFonts.ReadNative('f8:0:8140')} 'hash changed'
    Reject 'Changed PNG cannot export' {$fixtureFonts.Export([string[]]@('f8:0:8140'),"$run\exports")} 'hash changed'
    Copy-Item "$PSScriptRoot\FONT_MASK_LIBRARY\masks\f8-000.png" $staleMask -Force
    Add-Content (Join-Path $fixture $fonts.Manifest.Sources[0].Path) 'stale'
    Reject 'Changed original source blocks preview even of metadata-only entry' {$fixtureFonts.ReadNative('s7:1:2F-2F')} 'hash changed'
    Add-Content "$fixture\FONT_MASK_LIBRARY\manifest.json" ' '
    Reject 'Stale manifest cannot browse' {[DqixFontLibrary]::new($fixture,$null)} 'hash changed'
    if($OwnedUi -or $HiddenControls){
        function Pump([scriptblock]$Ready){$clock=[Diagnostics.Stopwatch]::StartNew();do{[Windows.Forms.Application]::DoEvents();if(& $Ready){return};if($clock.Elapsed.TotalSeconds -gt 120){throw 'Owned UI readiness timeout'};Start-Sleep -Milliseconds 15}while($true)}
        function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
        function ClickButton([string]$Name){
            $button=Control $Name
            if($HiddenControls){$button.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($button,[object[]]@([EventArgs]::Empty))|Out-Null}else{$button.PerformClick()}
        }
        $ownerProcess=Get-Process -Id 23024 -ErrorAction SilentlyContinue
        $viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'));$viewer.FontWorkspace=(Split-Path -Parent $PSScriptRoot)
        $viewer.SuppressErrorDialogs=$true;$viewer.NonActivatingInspection=$true;$viewer.AttachMaps($startup.Maps)
        if($HiddenControls){
            $null=$viewer.Handle
            $viewer.GetType().GetMethod('RefreshMatches',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,@())|Out-Null
        }else{$viewer.Show()}
        Pump {$viewer.PageReady}
        $expectedStart = if($HiddenControls){'Textures'}else{'All Files'}
        Assert 'Fonts and model work remain lazy at native startup' ($null -eq $viewer.FontBrowser -and $null -eq $viewer.ModelBrowser -and $viewer.ActiveSection -eq $expectedStart)
        $viewer.Selection.Set($library.Items[0].Id,$true)
        $search=Control 'Search';$search.Text='field_satori';Pump {$viewer.PageReady -and $viewer.VisibleResultCount -eq 8}
        $native=$viewer.InspectedAssetId
        $viewer.NavigateTo('Fonts');Pump {$viewer.PageReady}
        Assert 'Dedicated lazy Fonts section has all 539 identities and independent query' ($viewer.ActiveSection -eq 'Fonts' -and $viewer.VisibleResultCount -eq 539 -and $search.Text -eq '' -and ($HiddenControls -or (Control 'SectionFonts').Visible))
        $browser=$viewer.FontBrowser;$browser.SelectEntry('s7:1:2F-2F')
        Assert 'Zero-width metadata-only selection clears image with explicit wording' ($browser.PreviewReady -and $null -eq $browser.Canvas.Image -and $browser.StatusText.Contains('Metadata only'))
        $browser.SelectEntry('f8:0:8140')
        Assert 'Blank 8x8 has a real native preview, not metadata-only' ($browser.Canvas.Image.Width -eq 8 -and $browser.Canvas.Image.Height -eq 8)
        $browser.SetSelected('s7:72:3C-2C-3E',$true);$browser.SetSelected('s7:1:2F-2F',$true)
        $search.Text='s7';Pump {$viewer.VisibleResultCount -eq 245}
        $browser.SelectEntry('s7:72:3C-2C-3E');$browser.Canvas.Zoom=4;ClickButton 'ShowDetails'
        Assert 'Details exposes full metrics/raw keys without claiming special Unicode' ($browser.DetailsText.Contains('RawEntryHex') -and $browser.DetailsText.Contains('3C-2C-3E') -and $browser.DetailsShown)
        $viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
        Assert 'Native query/inspection/global basket restored untouched' ($search.Text -eq 'field_satori' -and $viewer.InspectedAssetId -eq $native -and $viewer.Selection.Count -eq 1)
        $viewer.NavigateTo('Fonts');Pump {$viewer.PageReady}
        Assert 'Font query/picks/native preview/zoom/details survive roundtrip' ($search.Text -eq 's7' -and $browser.SelectionCount -eq 2 -and $browser.CurrentEntryId -eq 's7:72:3C-2C-3E' -and $browser.Canvas.Zoom -eq 4 -and $browser.DetailsShown)
        (Control 'FontBank').SelectedItem='s7'
        $fontOut=$browser.ExportSelected("$run\exports")
        Assert 'Font UI export is independent of original-image selection' ($viewer.Selection.Count -eq 1 -and $browser.SelectionCount -eq 2 -and (Test-Path "$fontOut\verification.json"))
        $search.Text='no_such_font_xyz';Pump {$viewer.VisibleResultCount -eq 0}
        Assert 'No font search fallback or stale image' ($browser.VisibleEntryCount -eq 0 -and $null -eq $browser.Canvas.Image -and $browser.SelectionCount -eq 2)
        $viewer.NavigateTo('Sprites');Pump {$viewer.PageReady};$viewer.NavigateTo('Fonts')
        Assert 'Sprites and Fonts navigation preserves separate state and bank filter' ($search.Text -eq 'no_such_font_xyz' -and $viewer.Selection.Count -eq 1 -and $browser.SelectionCount -eq 2 -and (Control 'FontBank').SelectedItem -eq 's7')
        $viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
        $textureOut=$library.Export([string[]]@($library.Items[0].Id),"$run\exports",$null,$null)
        Assert 'Existing exact-native texture export still works' ($textureOut.AssetCount -eq 1 -and (Test-Path "$($textureOut.OutputDirectory)\verification.json"))
        if($null -ne $ownerProcess){Assert 'Owner PID remains running without restart/close' ($null -ne (Get-Process -Id 23024 -ErrorAction SilentlyContinue))}
        if(!$HiddenControls){$viewer.SaveWindowImage("$run\owned-font-integration.png")}
        Assert 'Hidden controls never opened a window' (!$HiddenControls -or !$viewer.Visible)
        $viewer.Close()
    }
    [ordered]@{Status='passed';OwnedNonActivatingUi=[bool]$OwnedUi;HiddenControls=[bool]$HiddenControls;Assertions=$checks.Count;Pixels=$pixels;Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    Write-Output "$($checks.Count) Fonts assertions passed: $run"
}catch{
    [ordered]@{Status='failed';OwnedNonActivatingUi=[bool]$OwnedUi;HiddenControls=[bool]$HiddenControls;Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    throw
}finally{if($null -ne $viewer){$viewer.Dispose()};if($null -ne $library){$library.Catalog.Dispose()};Clear-DqixTestRun -Path $run -Quiet}
