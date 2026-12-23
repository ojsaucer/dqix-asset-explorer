<# .SYNOPSIS
Opt-in real-resource, synthetic-catalog packaged startup and actual-control probe.
Copies only required ROM resources into a fresh disposable workspace. Not a cold
ROM-to-library run or manual visual acceptance; Test-DqixCleanRoom is separate.
#>
[CmdletBinding()]
param([string]$RomRoot,[string]$AppDirectory,[string]$TestRoot,[switch]$ProbeUI,[string]$DataRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$AppDirectory){$AppDirectory=Split-Path -Parent $PSScriptRoot}
$scriptDirectory=if(Test-Path -LiteralPath (Join-Path $scriptDirectory 'Initialize-DqixViewerStartup.ps1') -PathType Leaf){$AppDirectory}else{$PSScriptRoot}
$AppDirectory=[IO.Path]::GetFullPath($AppDirectory)
$script:checks=0
function Check([bool]$ok,[string]$why){if(!$ok){throw "FAIL: $why"};$script:checks++;Write-Host "PASS: $why"}
if($ProbeUI){
    $state=@{Phase=''}
    $result=& (Join-Path $scriptDirectory 'Initialize-DqixViewerStartup.ps1') -CheckpointPath (Join-Path $DataRoot 'checkpoint\viewer-checkpoint.json') -CacheDirectory (Join-Path $DataRoot 'VIEWER_USER_DATA\probe-cache') -SavedSelectionDirectory ($DataRoot+'-state\selections') -ProgressState $state -CancellationToken ([Threading.CancellationToken]::None)
    $viewer=$null
    try{
        [Windows.Forms.Application]::SetUnhandledExceptionMode([Windows.Forms.UnhandledExceptionMode]::ThrowException)
        Check ($result.FontEntries-eq 539 -and $result.SymbolEntries-eq 53) 'Initializer validates both pinned ROM packages'
        $viewer=[DqixTextureViewer]::new($result.Library,$result.SavedSelections)
        $viewer.SuppressErrorDialogs=$true
        $viewer.FontWorkspace=$result.DataWorkspace;$viewer.FontManifestSHA256=$result.FontManifestSHA256
        $viewer.SymbolWorkspace=$result.DataWorkspace;$viewer.SymbolPackageRelative=$result.SymbolPackageRelative;$viewer.SymbolManifestSHA256=$result.SymbolManifestSHA256
        Write-Host 'Showing actual-control probe'
        $viewer.Show();[Windows.Forms.Application]::DoEvents()
        Check ([string]::IsNullOrEmpty($viewer.LastError)) ('Actual form opens without an operation error: '+$viewer.LastError)
        Write-Host 'Navigating to Fonts'
        $viewer.NavigateTo('Fonts');[Windows.Forms.Application]::DoEvents()
        Check ($viewer.FontBrowser.FontsAvailable -and $viewer.FontBrowser.VisibleEntryCount-eq 539) 'Actual Fonts section loads generated schema-2 package'
        $viewer.FontBrowser.SelectEntry('f8:1:8144')
        Check ($viewer.FontBrowser.PreviewReady -and $null-ne $viewer.FontBrowser.Canvas.Image) 'Generated font preview displays'
        $viewer.FontBrowser.SetSelected('f8:1:8144',$true)
        $exports=$DataRoot+'-exports';[void][IO.Directory]::CreateDirectory($exports)
        $fontExport=$viewer.FontBrowser.ExportSelected($exports)
        Check (Test-Path -LiteralPath (Join-Path $fontExport 'f8-001.png')) 'Generated font selection exports'
        $viewer.NavigateTo('Symbols');[Windows.Forms.Application]::DoEvents()
        Check ($null-ne $viewer.SymbolBrowser.Library -and $viewer.SymbolBrowser.VisibleEntryCount-eq 53) 'Actual Symbols section discovers checkpoint-bound package'
        $viewer.SymbolBrowser.SelectEntry('obj-bt3-en-cell021');$viewer.SymbolBrowser.SelectContext('rom-source-palette-candidate')
        Check ($viewer.SymbolBrowser.PreviewReady -and $null-ne $viewer.SymbolBrowser.Canvas.Image -and $viewer.SymbolBrowser.StatusText-match 'NOT AN ADMITTED GAME PALETTE') 'Generated symbol preview retains candidate warning'
        $symbolExport=$viewer.SymbolBrowser.ExportCurrentPng($exports)
        Check (Test-Path -LiteralPath (Join-Path $symbolExport 'symbol-000.png')) 'Generated current symbol PNG exports'
    }finally{if($null-ne $viewer){$viewer.Dispose()};$result.Library.Catalog.Dispose()}
    Write-Host "PASS: $script:checks actual-control resource checks"
    exit 0
}
if(!$RomRoot){throw 'Supply -RomRoot for this opt-in integration probe.'}
. "$PSScriptRoot\DqixResourcePackages.ps1"
. "$PSScriptRoot\DqixValidationProcess.ps1"
if(!$TestRoot){$TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\ri-'+[guid]::NewGuid().ToString('N').Substring(0,8))}
$root=Assert-DqixFreshOutput $TestRoot @($RomRoot,$AppDirectory)
[void][IO.Directory]::CreateDirectory($root)
$data=Join-Path $root 'data';[void][IO.Directory]::CreateDirectory($data)
foreach($relative in @('data\data\pack_lv5\fi_s7.bin','data\data\pack_lv5\fi_me.bin','data\data\pack_lv5\fd_s7.bin','data\data\pack_lv5\fd_me.bin','data\data\pack_lv5\font_lv5.gp2','data\data\ani\obj_bt3.gp2','data\data\ani\obj_tm.gp2','data\data\ani\windata3.bncg')){
    $target=Join-Path $data ('UNPACKED\'+$relative);[void][IO.Directory]::CreateDirectory((Split-Path $target -Parent));Copy-Item -LiteralPath (Join-Path $RomRoot $relative) -Destination $target
}
# Copy the initializer's hash-bound native runtime evidence, not private packages.
$evidence=Get-Content -LiteralPath (Join-Path $AppDirectory 'data\dqix-sprite-layout-evidence.json') -Raw|ConvertFrom-Json
foreach($resource in $evidence.RuntimeResources){
    if(!$resource.RelativePath.StartsWith('UNPACKED\',[StringComparison]::Ordinal)){throw 'Unexpected runtime source root.'}
    $target=Join-Path $data $resource.RelativePath;[void][IO.Directory]::CreateDirectory((Split-Path $target -Parent))
    Copy-Item -LiteralPath (Join-Path $RomRoot $resource.RelativePath.Substring(9)) -Destination $target
}
function Child([string]$arguments,[string]$name){
    $result=Invoke-DqixValidationProcess ('-NoProfile -STA -ExecutionPolicy Bypass '+$arguments) (Join-Path $root $name) 600000
    if($result.ExitCode-ne 0){throw "Integration child failed: $name; see $root\$name.stderr"}
}
Child ('-File "'+$AppDirectory+'\Export-DqixFontMasks.ps1" -RomRoot "'+$data+'\UNPACKED" -OutputPath "'+$data+'\FONT_MASK_LIBRARY"') 'fonts'
Child ('-File "'+$AppDirectory+'\Export-DqixRomSymbols.ps1" -Workspace "'+$data+'"') 'symbols'
$rom='a'*64;$fingerprint='b'*64;$none=[Threading.CancellationToken]::None
[ordered]@{SchemaVersion=1;Stage='extraction';RomSHA256=$rom;Fingerprint=$fingerprint;Files=@([DqixPreparationFiles]::Capture((Join-Path $data 'UNPACKED'),$data,$none))}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $data 'stage-extraction.json') -Encoding UTF8
foreach($spec in @(@('fonts','FONT_MASK_LIBRARY'),@('symbols','SYMBOL_LIBRARY_ROM'))){
    [ordered]@{SchemaVersion=1;Stage=$spec[0];RomSHA256=$rom;Fingerprint=$fingerprint;Files=@([DqixPreparationFiles]::Capture((Join-Path $data $spec[1]),$data,$none))}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $data ('stage-'+$spec[0]+'.json')) -Encoding UTF8
}
Add-Type -AssemblyName System.Drawing
$png=Join-Path $data 'fixture.png';$image=[Drawing.Bitmap]::new(2,2)
try{$image.SetPixel(0,0,[Drawing.Color]::Red);$image.Save($png,[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
$candidate=Join-Path $data 'candidate.csv'
[pscustomobject]@{ImagePath=$png;Source='synthetic-native';SourcePath=$png;SourceSHA256=(Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash;SourceTexture='fixture';Palette='embedded';Evidence='synthetic catalog fixture';Kind='nitro-texture';Category='UI';Language='English';OriginalId='fixture:1';Layout='row-major'}|Export-Csv -LiteralPath $candidate -NoTypeInformation
Child ('-File "'+$AppDirectory+'\Build-DqixTextureLibrary.ps1" -CandidatePath "'+$candidate+'" -OutputDirectory "'+$data+'\TEXTURE_LIBRARY"') 'library'
Copy-Item -LiteralPath $candidate -Destination (Join-Path $data 'TEXTURE_LIBRARY\candidates.csv')
Child ('-File "'+$AppDirectory+'\New-DqixRomCheckpoint.ps1" -ManifestDirectory "'+$data+'\TEXTURE_LIBRARY" -SourceRoot "'+$data+'" -OutputDirectory "'+$data+'\checkpoint" -RomSHA256 '+$rom+' -IncludeResourcePackages') 'checkpoint'
Child ('-File "'+$AppDirectory+'\Start-DqixTextureViewer.ps1" -CheckpointPath "'+$data+'\checkpoint\viewer-checkpoint.json" -Workspace "'+$root+'\launcher-state" -ValidateOnly') 'launcher'
$stdout=[IO.File]::ReadAllText((Join-Path $root 'launcher.stdout'))
Check ($stdout-match 'FontEntries\s*:\s*539' -and $stdout-match 'SymbolEntries\s*:\s*53') 'Actual packaged launcher validates resource counts'
Child ('-File "'+$PSCommandPath+'" -ProbeUI -AppDirectory "'+$AppDirectory+'" -DataRoot "'+$data+'"') 'ui'
Check $true 'Packaged initializer and actual Fonts/Symbols controls pass'
$override=Invoke-DqixValidationProcess ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$AppDirectory+'\Start-DqixTextureViewer.ps1" -CheckpointPath "'+$data+'\checkpoint\viewer-checkpoint.json" -Workspace "'+$root+'\launcher-state" -SymbolPackageRelative SYMBOL_LIBRARY_OTHER -ValidateOnly') (Join-Path $root 'override') 600000
Check ($override.ExitCode-ne 0 -and [IO.File]::ReadAllText((Join-Path $root 'override.stderr'))-match 'Symbol override differs') 'ValidateOnly refuses a conflicting symbol override'
$nativePath=Join-Path $data 'UNPACKED\data\data\pack_lv5\fi_s7.bin';$nativeBytes=[IO.File]::ReadAllBytes($nativePath)
try{
    [IO.File]::AppendAllText($nativePath,'changed fixture')
    $changed=Invoke-DqixValidationProcess ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$AppDirectory+'\Start-DqixTextureViewer.ps1" -CheckpointPath "'+$data+'\checkpoint\viewer-checkpoint.json" -Workspace "'+$root+'\launcher-state" -ValidateOnly') (Join-Path $root 'changed-source') 600000
    Check ($changed.ExitCode-ne 0 -and [IO.File]::ReadAllText((Join-Path $root 'changed-source.stderr'))-match 'ROM resource source hash changed') 'Actual launcher fails closed after native font source tampering'
}finally{[IO.File]::WriteAllBytes($nativePath,$nativeBytes)}
$releasePath=Join-Path $AppDirectory 'release-manifest.json';$releaseHash=$null
if(Test-Path -LiteralPath $releasePath){
    $releaseHash=(Get-FileHash -LiteralPath $releasePath -Algorithm SHA256).Hash
    $release=Get-Content -LiteralPath $releasePath -Raw|ConvertFrom-Json
    foreach($file in $release.Files){if((Get-FileHash -LiteralPath (Join-Path $AppDirectory $file.Path) -Algorithm SHA256).Hash-ine $file.SHA256){throw 'Packaged application bytes changed during resource tests.'}}
    Check (@(Get-ChildItem -LiteralPath $AppDirectory -Recurse -File).Count-eq @($release.Files).Count+1) 'Application bundle retains exact public file set, with no generated game data'
}
[ordered]@{Status='passed';AppDirectory=$AppDirectory;ReleaseManifestSHA256=$releaseHash;DataRoot=$data;SyntheticCatalog=$true;SyntheticRomIdentity=$true;RealResourceBytes=$true;FontEntries=539;SymbolEntries=53;MainChecks=$script:checks;ActualControlChecks=8}|
    ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $root 'evidence.json') -Encoding UTF8
Write-Host "PASS: packaged-resource integration; synthetic catalog/ROM identity, real resource bytes. Evidence: $root"
