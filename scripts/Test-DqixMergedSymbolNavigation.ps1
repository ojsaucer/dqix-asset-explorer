<#
.SYNOPSIS
Exercises a pinned candidate through actual hidden startup and all viewer sections.
.DESCRIPTION
Separate process from native-proof helper compilation. No visible window or owner
cache/selection write: all generated caches and selections belong to the test run.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$PackageRelative,
    [Parameter(Mandatory=$true)][string]$ManifestSHA256,
    [Parameter(Mandatory=$true)][string]$CheckpointPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use fresh Windows PowerShell -STA.'}
$root=[IO.Path]::GetFullPath($Workspace)
$run=Join-Path $root ('TEST_SYMBOLS\merged-navigation-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\compiler-work")
[void][IO.Directory]::CreateDirectory("$run\exports")
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
$checks=[Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Value){$checks.Add(@{Test=$Name;Passed=$Value});if(!$Value){throw $Name}}
$protected=@{}
foreach($folder in @('VIEWER_USER_DATA','SYMBOL_LIBRARY_MAIN_CONTEXT_RESOLVER_20261014_D','FONT_MASK_LIBRARY')){
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $folder) -File -Recurse){$protected[$file.FullName]=(Get-FileHash -LiteralPath $file.FullName).Hash}
}
foreach($name in @('Open-DqixTextureViewer.cmd','Start-DqixTextureViewer.ps1','DqixSymbols.cs','DqixFonts.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs')){$protected[($(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) }))]=(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) }))).Hash}
$protected[[IO.Path]::GetFullPath($CheckpointPath)]=(Get-FileHash -LiteralPath $CheckpointPath).Hash
$textures=$null;$viewer=$null
try {
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    $textures=$startup.Library
    $textures.ModelOptions.CacheDirectory="$run\model-cache"
    $viewer=[DqixTextureViewer]::new($textures,"$run\selections")
    $viewer.FontWorkspace=$root;$viewer.SymbolWorkspace=$root;$viewer.SymbolPackageRelative=$PackageRelative;$viewer.SymbolManifestSHA256=$ManifestSHA256;$viewer.SuppressErrorDialogs=$true
    if($startup.Maps.Count){$viewer.AttachMaps($startup.Maps)}
    Check 'Candidate Symbols remains lazy during actual hidden native bootstrap' ($null -eq $viewer.SymbolBrowser)
    foreach($section in @('Sprites','Maps','Models','Fonts','Symbols','Textures')){
        $viewer.NavigateTo($section)
        Check "Actual hidden section navigation $section without visible window" ($viewer.ActiveSection -eq $section -and !$viewer.Visible)
    }
    $viewer.NavigateTo('Symbols')
    $browser=$viewer.SymbolBrowser
    Check 'Actual viewer first-result main preview autoloads without explicit context choice' ($browser.CurrentEntryId -eq 'windata3-v000' -and $browser.CurrentContextId -eq 'main-topmenu-vocation-cursor42-loaded' -and $null -ne $browser.Canvas.Image -and $browser.SelectionCount -eq 0)
    $list=$browser.Controls.Find('SymbolEntries',$true)[0]
    $list.SelectedItem=$browser.Library.ById['obj-bt3-en-cell021']
    Check 'Actual viewer battle ListBox selection auto-loads bounded sub context' ($browser.CurrentEntryId -eq 'obj-bt3-en-cell021' -and $browser.CurrentContextId -eq 'sub-battle-status-cell021-original-bank-loaded' -and $null -ne $browser.Canvas.Image -and $null -eq $browser.LastError)
    $context=$browser.CurrentContextId;$hash=[DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image)
    $browser.SetSelected('obj-bt3-en-cell021',$context,$true)
    foreach($section in @('Fonts','Maps','Models','Textures','Symbols')){$viewer.NavigateTo($section)}
    Check 'Actual battle context pixels and pick survive other sections, canonical basket untouched' ($browser.CurrentContextId -eq $context -and $browser.SelectionCount -eq 1 -and $viewer.Selection.Count -eq 0 -and [DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image) -eq $hash)
    $browser.SetSharedQuery('obj-bt3-en-cell029')
    Check 'Actual viewer filtered first-result cell29 auto-previews source/index only' ($browser.VisibleEntryCount -eq 1 -and $browser.CurrentContextId -eq 'sub-battle-status-cell029-original-bank-loaded' -and $null -ne $browser.Canvas.Image)
    $browser.SetSharedQuery('obj-bt3-en-cell025')
    Check 'Actual viewer filtered blocked cell25 shows blocker without substitute image' ($null -eq $browser.Canvas.Image -and $null -eq $browser.CurrentContextId -and $browser.StatusText -match 'Bank14')
    $browser.SetSelected('obj-bt3-en-cell025',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)
    $output=$browser.ExportSelected("$run\exports")
    $metadata=Get-Content -LiteralPath "$output\symbol-export.json" -Raw|ConvertFrom-Json
    Check 'Actual hidden viewer exports exact battle PNG plus explicit blocked metadata-only pick' ($metadata.Entries.Count -eq 2 -and @($metadata.Entries|Where-Object MetadataOnly).Count -eq 1 -and (Get-FileHash -LiteralPath (Join-Path $output (@($metadata.Entries|Where-Object {!$_.MetadataOnly})[0].OutputPng))).Hash -ieq $browser.Library.ById['obj-bt3-en-cell021'].Contexts[0].SHA256)
    foreach($path in $protected.Keys){Check "Protected owner/live/font/helper/checkpoint bytes unchanged: $path" ((Get-FileHash -LiteralPath $path).Hash -ceq $protected[$path])}
    $completion=[ordered]@{Status='passed-actual-hidden-merged-viewer';Assertions=$checks.Count;Checks=$checks.ToArray();PackageRelative=$PackageRelative;ManifestSHA256=$ManifestSHA256;CheckpointSHA256=$protected[[IO.Path]::GetFullPath($CheckpointPath)];ProtectedHashes=$protected;ExactSelectionExportRelative=$output.Substring($root.Length+1);VisibleUiLaunched=$false;OwnerRestarted=$false;Activated=$false}
    [IO.File]::WriteAllText("$run\completion.private.json",($completion|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status=$completion.Status;Assertions=$checks.Count;CompletionRelative=$run.Substring($root.Length+1)+'\completion.private.json';CompletionSHA256=(Get-FileHash -LiteralPath "$run\completion.private.json").Hash}
}finally{
    if($null -ne $viewer){$viewer.Dispose()}
    if($null -ne $textures){$textures.Catalog.Dispose()}
    Remove-Item -LiteralPath "$run\compiler-work" -Recurse -Force
}
