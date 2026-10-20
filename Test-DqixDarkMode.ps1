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
$paths=@('DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs',
    'DqixTextureViewer.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs',
    'DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs',
    'DqixModelResources.cs','DqixAreaScenes.cs','DqixBrowserAdapter.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs',
    'DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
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

    [ordered]@{Status='passed';Assertions=$checks.Count;FixtureDirectory=$run;NativePNGsChanged=$false;Checks=$checks.ToArray()} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    "$($checks.Count) dark-mode assertions passed: $run"
}catch{
    [ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    throw
}finally{if($null -ne $viewer){$viewer.Dispose()}}
