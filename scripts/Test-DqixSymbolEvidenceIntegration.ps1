<#
.SYNOPSIS
Validates an explicitly approved private palette adapter through the real builder,
library, browser and hidden startup. No palette consumer is inferred here.
.DESCRIPTION
This deliberately bounded historical test accepts ONLY the 13-main/40-unresolved
adapter. Use Test-DqixMergedSymbolEvidence.ps1 and Test-DqixMergedSymbolNavigation.ps1
for an additive 21-context battle candidate; never relax the native main proof
assertions or feed that candidate into this older fixture.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$ApprovedPackageRelative,
    [Parameter(Mandatory=$true)][string]$ApprovedManifestSHA256,
    [Parameter(Mandatory=$true)][string]$PreparedPackageRelative,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$ResolverBindingRelative,
    [Parameter(Mandatory=$true)][string]$ApprovedResolverBindingSHA256,
    [Parameter(Mandatory=$true)][string]$ResolverInputsRelative,
    [Parameter(Mandatory=$true)][string]$ResolverInputsSHA256
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use a fresh Windows PowerShell -STA process.'}
$root=[IO.Path]::GetFullPath($Workspace)
$runRelative='TEST_SYMBOLS\actual-'+[guid]::NewGuid().ToString('N')
$run=Join-Path $root $runRelative
[void][IO.Directory]::CreateDirectory("$run\compiler-work")
[void][IO.Directory]::CreateDirectory("$run\exports")
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()}
    Assert $Name ($message -match $Pattern)
}
function Write-Json([string]$Path,$Object){[IO.File]::WriteAllText($Path,($Object|ConvertTo-Json -Depth 40),[Text.UTF8Encoding]::new($false))}
$approvedRoot=[DqixSymbolLibrary]::RelativeFile($root,$ApprovedPackageRelative)
$approvedPath=[DqixSymbolLibrary]::RelativeFile($approvedRoot,'manifest.json')
Assert 'Explicit approved adapter manifest bytes match supplied approval' ([DqixSymbolLibrary]::Hash($approvedPath) -ieq $ApprovedManifestSHA256)
$approved=Get-Content -LiteralPath $approvedPath -Raw|ConvertFrom-Json
Assert 'Approved scope has 53 real identities, 13 contexts, 40 unresolved battle identities' (!$approved.SyntheticFixture -and $approved.Entries.Count -eq 53 -and @($approved.Entries|Where-Object {$_.Contexts.Count -eq 1}).Count -eq 13 -and @($approved.Entries|Where-Object {$_.Contexts.Count -eq 0}).Count -eq 40)
$sourceHashes=[ordered]@{}
foreach($file in @($approved.Sources)+@($approved.Evidence)){
    $path=[DqixSymbolLibrary]::RelativeFile($root,$file.Path)
    $hash=[DqixSymbolLibrary]::Hash($path)
    Assert "Approved input $($file.Id) bound to unchanged actual bytes" ($hash -ieq $file.SHA256)
    $sourceHashes[$file.Path]=$hash
}
$receiptFile=@($approved.Evidence|Where-Object {$_.Id -eq 'source-bound-receipt'})[0]
$nativeReceipt=Get-Content -LiteralPath (Join-Path $root $receiptFile.Path) -Raw|ConvertFrom-Json
Assert 'Approval relies on separately executed native consumer/pixel proof, not ComputeBinding' ($nativeReceipt.Schema -eq 'dqix.symbol.source-bound-receipt.v1' -and $nativeReceipt.Mechanism -eq 'standard-obj4-ncer-nclr-pcmp-selected-engine' -and $nativeReceipt.IndependentValidation.Status -eq 'passed' -and $nativeReceipt.IndependentValidation.IndependentRgbaPixels -eq 3328 -and $nativeReceipt.IndependentValidation.NativeArmBranchesVerified -eq 227)
$resolverBindingPath=[DqixSymbolLibrary]::RelativeFile($root,$ResolverBindingRelative)
$resolverInputsPath=[DqixSymbolLibrary]::RelativeFile($root,$ResolverInputsRelative)
Assert 'Explicit resolver input map is independently fingerprint-bound' ([DqixSymbolLibrary]::Hash($resolverInputsPath) -ieq $ResolverInputsSHA256)
$serializer=[Web.Script.Serialization.JavaScriptSerializer]::new();$serializer.MaxJsonLength=16*1024*1024
$binding=$serializer.Deserialize([IO.File]::ReadAllText($resolverBindingPath),[DqixPaletteContexts+Binding])
$resources=[Collections.Generic.Dictionary[string,byte[]]]::new([StringComparer]::Ordinal)
foreach($input in (Get-Content -LiteralPath $resolverInputsPath -Raw|ConvertFrom-Json)){
    $path=[DqixSymbolLibrary]::RelativeFile($root,$input.Path)
    Assert "Resolver resource $($input.Id) exact bytes" ([DqixSymbolLibrary]::Hash($path) -ieq $input.SHA256)
    $resources.Add($input.Id,[IO.File]::ReadAllBytes($path))
    $sourceHashes[$input.Path]=$input.SHA256
}
$sourceHashes[$ResolverBindingRelative]=[DqixSymbolLibrary]::Hash($resolverBindingPath)
$sourceHashes[$ResolverInputsRelative]=$ResolverInputsSHA256
# The caller supplies the reviewed native-context pin; this is not computed from
# an arbitrary candidate declaration and immediately promoted to approval.
$resolved=[DqixPaletteContexts]::Resolve($binding.Id,[DqixPaletteContexts+Binding[]]@($binding),$ApprovedResolverBindingSHA256,$resources)
Assert 'Reusable resolver admits only the externally approved main context' ($resolved.Id -eq 'main-topmenu-vocation-cursor42-loaded' -and $resolved.Engine -eq 'main' -and $resolved.Bank -eq 7 -and $resolved.BindingSHA256 -ieq $ApprovedResolverBindingSHA256)
$resolverPixels=0;$resolverEntries=[Collections.Generic.List[object]]::new()
foreach($entry in $approved.Entries){foreach($context in $entry.Contexts){
    Assert "$($entry.Id) selected context matches externally approved resolver" ($context.Id -eq $resolved.Id -and $context.PaletteFingerprint -ieq $resolved.PaletteRangeSHA256)
    $graphics=@($approved.Sources|Where-Object {$_.Id -eq $entry.Layout.GraphicsSourceId})[0]
    $tiles=[DqixGraphics]::ReadTiles([IO.File]::ReadAllBytes((Join-Path $root $graphics.Path)))
    $group=[DqixGraphics+Tiles]::new();$group.Bits=4;$group.Count=4;$group.Width=2;$group.Height=2;$group.Pixels=[byte[]]::new(128)
    [Array]::Copy($tiles.Pixels,[int]$entry.Layout.FirstTile*32,$group.Pixels,0,128)
    $rendered=$resolved.RenderTiles($group)
    $original=[Drawing.Bitmap]::new((Join-Path $approvedRoot $context.Png))
    try{
        Assert "$($entry.Id) reusable resolver exact native RGBA fingerprint before package production" ([DqixSymbolLibrary]::RgbaHash($rendered) -ieq $context.RgbaSHA256 -and $rendered.Width -eq $entry.Width -and $rendered.Height -eq $entry.Height)
        for($y=0;$y -lt $rendered.Height;$y++){for($x=0;$x -lt $rendered.Width;$x++){
            if($rendered.GetPixel($x,$y).ToArgb() -ne $original.GetPixel($x,$y).ToArgb()){throw "Resolver changed approved native RGBA $($entry.Id) $x,$y"}
            $resolverPixels++
        }}
        $resolverEntries.Add([ordered]@{EntryId=$entry.Id;ContextId=$context.Id;RgbaSHA256=[DqixSymbolLibrary]::RgbaHash($rendered);OriginalPngSHA256=$context.SHA256})
    }finally{$rendered.Dispose();$original.Dispose()}
}}
Assert 'Reusable resolver matches all 3328 approved real pixels before builder/preview/export' ($resolverPixels -eq 3328)
Reject 'Resolver cannot auto-approve an arbitrary or wrong external pin' {[DqixPaletteContexts]::Resolve($binding.Id,[DqixPaletteContexts+Binding[]]@($binding),('0'*64),$resources)} 'approved|fingerprint'
Reject 'Resolver cannot silently select the unresolved sub-engine context' {[DqixPaletteContexts]::Resolve('sub-skillmenu-cursor32',[DqixPaletteContexts+Binding[]]@($binding),$ApprovedResolverBindingSHA256,$resources)} 'context'
$resolverReceiptRelative=$runRelative+'\resolver-validation.json'
Write-Json (Join-Path $root $resolverReceiptRelative) ([ordered]@{Status='verified-before-production-preview-export';ContextId=$resolved.Id;ExternallyApprovedBindingSHA256=$ApprovedResolverBindingSHA256;BindingRelative=$ResolverBindingRelative;BindingFileSHA256=[DqixSymbolLibrary]::Hash($resolverBindingPath);InputMapRelative=$ResolverInputsRelative;InputMapSHA256=$ResolverInputsSHA256;ResolverHelperSHA256=(Get-FileHash -LiteralPath "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixPaletteContexts.cs").Hash;OriginalApprovedAdapterManifestSHA256=$ApprovedManifestSHA256;IndependentApprovedRgbaComparisons=$resolverPixels;Entries=$resolverEntries.ToArray();Scope=$resolved.ContextBoundary;SecondRealConsumerClaimed=$false;SyntheticMechanismPromoted=$false;CandidateHashTreatedAsApproval=$false})
$resolverReceiptSHA256=[DqixSymbolLibrary]::Hash((Join-Path $root $resolverReceiptRelative))
$sourceHashes[$resolverReceiptRelative]=$resolverReceiptSHA256
$approved|Add-Member -NotePropertyName ResolverValidation -NotePropertyValue ([ordered]@{Path=$resolverReceiptRelative;SHA256=$resolverReceiptSHA256;HelperSHA256=(Get-FileHash -LiteralPath "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixPaletteContexts.cs").Hash;ExternallyApprovedBindingSHA256=$ApprovedResolverBindingSHA256}) -Force
$originalApprovedRaw=Get-Content -LiteralPath $approvedPath -Raw
foreach($entry in $approved.Entries){foreach($context in $entry.Contexts){
    $context.Png=$ApprovedPackageRelative+'\'+$context.Png
}}
$inputRelative=$runRelative+'\approved-builder-input.json'
Write-Json (Join-Path $root $inputRelative) $approved
$seal=& "$PSScriptRoot\Build-DqixSymbolLibrary.ps1" -Workspace $root -SourceEvidenceManifestRelative $inputRelative -SourceEvidenceManifestSHA256 ([DqixSymbolLibrary]::Hash((Join-Path $root $inputRelative))) -PackageRelative $PreparedPackageRelative
$library=[DqixSymbolLibrary]::new($root,$PreparedPackageRelative,$seal.ManifestSHA256,$null)
$picks=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$browser=$null;$viewer=$null;$textures=$null
try{
    Assert 'Fresh persistent package is real evidence, not a synthetic/default activation' (!$seal.SyntheticFixture -and $seal.Entries -eq 53 -and $seal.Contexts -eq 13 -and $PreparedPackageRelative -ne 'SYMBOL_LIBRARY')
    $prepared=Get-Content -LiteralPath (Join-Path $root "$PreparedPackageRelative\manifest.json") -Raw|ConvertFrom-Json
    Assert 'Builder preserves typed native receipt references and pending contracts' ($null -ne $prepared.SourceBoundReceipts -and $prepared.SourceBoundReceipts.Count -eq 1 -and $prepared.Entries[0].PendingContexts.Count -eq 1 -and $prepared.Entries[0].Layout.TileOrder -eq 'TL,TR,BL,BR')
    $pixels=0
    foreach($entry in $prepared.Entries){
        if($entry.Contexts.Count -eq 0){
            Assert "$($entry.Id) unresolved and explicitly image-free" (![string]::IsNullOrWhiteSpace($entry.UnresolvedReason))
            Reject "$($entry.Id) cannot silently preview" {$library.ReadNative($entry.Id,'main-topmenu-vocation-cursor42-loaded',$false)} 'explicit'
            continue
        }
        $context=$entry.Contexts[0]
        Assert "$($entry.Id) only approved main cursor42 context, bank7; sub context pending" ($context.Id -eq 'main-topmenu-vocation-cursor42-loaded' -and $context.Status -eq 'proven-game-colors' -and $context.Bank -eq 7 -and $context.PaletteOffset -eq 264 -and $context.PaletteLength -eq 32 -and $entry.PendingContexts[0].Status -eq 'metadata-only-pending')
        $graphics=@($prepared.Sources|Where-Object {$_.Id -eq $entry.Layout.GraphicsSourceId})[0]
        $palette=@($prepared.Sources|Where-Object {$_.Id -eq $context.PaletteSourceId})[0]
        $graphicsBytes=[IO.File]::ReadAllBytes((Join-Path $root $graphics.Path))
        $paletteBytes=[IO.File]::ReadAllBytes((Join-Path $root $palette.Path))
        Assert "$($entry.Id) layout text fingerprint retained" ([DqixSymbolLibrary]::Hash([Text.Encoding]::UTF8.GetBytes($entry.LayoutFingerprintData)) -ieq $entry.LayoutFingerprint)
        Assert "$($entry.Id) declared source native range/geometry retained" ($entry.Layout.ByteLength -eq 128 -and $entry.Layout.FirstTile -eq 40+4*$entry.Index -and $entry.Layout.TileCount -eq 4 -and $entry.Layout.Width -eq 16 -and $entry.Layout.Height -eq 16)
        $image=$library.ReadNative($entry.Id,$context.Id,$false)
        try{
            for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
                $tile=[int][Math]::Floor($x/8)+2*[int][Math]::Floor($y/8)
                $offset=[int]$entry.Layout.ByteOffset+$tile*32+($y%8)*4+[int][Math]::Floor(($x%8)/2)
                $index=([int]$graphicsBytes[$offset] -shr (4*($x%2))) -band 15
                $pixel=$image.GetPixel($x,$y)
                if($index -eq 0){$expected=[Drawing.Color]::FromArgb(0,0,0,0)}
                else{
                    $word=[BitConverter]::ToUInt16($paletteBytes,[int]$context.PaletteOffset+2*$index)
                    $r=$word -band 31;$g=($word -shr 5) -band 31;$b=($word -shr 10) -band 31
                    $expected=[Drawing.Color]::FromArgb(255,(($r -shl 3) -bor ($r -shr 2)),(($g -shl 3) -bor ($g -shr 2)),(($b -shl 3) -bor ($b -shr 2)))
                }
                if($pixel.ToArgb() -ne $expected.ToArgb()){throw "Actual approved native index/palette pixel mismatch $($entry.Id) $x,$y"}
                $pixels++
            }}
        }finally{$image.Dispose()}
        $picks.Add($entry.Id,$context.Id)
    }
    Assert 'All 3328 real PNG pixels equal separately read original index/RGB555/alpha bytes' ($pixels -eq 3328)
    $out=$library.Export($picks,"$run\exports",$false)
    $metadata=Get-Content -LiteralPath "$out\symbol-export.json" -Raw|ConvertFrom-Json
    Assert 'Actual export contains exactly 13 real PNG identities with complete source manifest, no replacement claim' ($metadata.Entries.Count -eq 13 -and !$metadata.SyntheticFixture -and !$metadata.NativeReplacementReady -and $metadata.SourceManifest.Entries.Count -eq 53 -and $metadata.SourceManifest.Entries[0].PendingContexts.Count -eq 1 -and !(Test-Path "$out\INCOMPLETE.txt"))
    foreach($item in $metadata.Entries){
        Assert "$($item.Entry.Id) PNG export preserves exact original bytes" ((Get-FileHash -LiteralPath (Join-Path $out $item.OutputPng)).Hash -ieq $item.Entry.Contexts[0].SHA256)
    }
    $allPicks=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach($entry in $library.Manifest.Entries){
        $allPicks.Add($entry.Id,$(if($entry.Contexts.Length -eq 0){[DqixSymbolLibrary]::UnresolvedMetadataContext}else{$entry.Contexts[0].Id}))
    }
    $allOutput=$library.Export($allPicks,"$run\exports",$false)
    $allMetadata=Get-Content -LiteralPath "$allOutput\symbol-export.json" -Raw|ConvertFrom-Json
    $allVerification=Get-Content -LiteralPath "$allOutput\verification.json" -Raw|ConvertFrom-Json
    Assert 'All 53 actual source identities export explicitly: 13 PNGs and 40 unresolved metadata-only records' ($allMetadata.Entries.Count -eq 53 -and @($allMetadata.Entries|Where-Object MetadataOnly).Count -eq 40 -and $allVerification.Pngs -eq 13 -and $allVerification.MetadataOnlyEntries -eq 40 -and !(Test-Path "$allOutput\INCOMPLETE.txt"))
    foreach($item in $allMetadata.Entries){
        if($item.MetadataOnly){Assert "$($item.Entry.Id) metadata-only export has explicit blocker, no fake PNG/context" ($null -eq $item.OutputPng -and $null -eq $item.SelectedContext -and $item.Status -eq 'palette-unresolved-metadata-only' -and ![string]::IsNullOrWhiteSpace($item.Reason))}
        else{Assert "$($item.Entry.Id) all-identity PNG export remains exact" ((Get-FileHash -LiteralPath (Join-Path $allOutput $item.OutputPng)).Hash -ieq $item.Entry.Contexts[0].SHA256)}
    }
    $browser=[DqixSymbolBrowser]::new($root,$PreparedPackageRelative,$seal.ManifestSHA256,$null)
    $browser.SelectEntry('windata3-v000')
    Assert 'Actual source automatically loads its sole proven palette context' ($browser.CurrentContextId -eq 'main-topmenu-vocation-cursor42-loaded' -and $null -ne $browser.Canvas.Image -and $browser.SelectionCount -eq 0)
    $browser.SelectContext('main-topmenu-vocation-cursor42-loaded')
    Assert 'Actual approved game-color preview is visible, explicitly scoped and non-synthetic' ($browser.PreviewReady -and $null -ne $browser.Canvas.Image -and $browser.StatusText.Contains('proven-game-colors') -and !$browser.StatusText.Contains('SYNTHETIC'))
    $nativeHash=[DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image)
    foreach($zoom in @(1,2,4,8)){$browser.Controls.Find('SymbolZoom',$true)[0].SelectedItem=$zoom;Assert "Actual display zoom $zoom preserves exact pixels" ([DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image) -eq $nativeHash)}
    foreach($background in @([DqixPreviewBackground]::Checkerboard,[DqixPreviewBackground]::White,[DqixPreviewBackground]::Black,[DqixPreviewBackground]::Gray)){
        $browser.Canvas.Appearance.Background=$background;Assert "Actual $background background preserves exact RGBA" ([DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image) -eq $nativeHash)
    }
    $browser.SelectEntry('obj-bt3-en-cell020')
    Assert 'Actual battle cell20 remains explicit palette-unresolved with its blocker and no grayscale substitution' ($null -eq $browser.Canvas.Image -and $null -eq $browser.CurrentContextId -and $browser.VisibleEntryCount -eq 53 -and $browser.StatusText.Contains($library.ById['obj-bt3-en-cell020'].UnresolvedReason))
    $browser.SetSelected('obj-bt3-en-cell020',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)
    Assert 'Unresolved metadata-only pick is an explicit separate action, not a palette choice' ($browser.SelectionCount -eq 1 -and $null -eq $browser.CurrentContextId -and $null -eq $browser.Canvas.Image)
    Reject 'Resolved sources cannot masquerade as unresolved metadata-only picks' {$browser.SetSelected('windata3-v000',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)} 'unresolved source'
    Reject 'Unapproved context cannot replace approved main palette' {$browser.SelectContext('sub-skillmenu-cursor32')} 'unavailable'
    Reject 'Non-fixture game colors require explicit approval pin' {[DqixSymbolLibrary]::new($root,$PreparedPackageRelative,$null,$null)} 'explicitly approved'
    Reject 'Wrong approved package fingerprint cannot load' {[DqixSymbolLibrary]::new($root,$PreparedPackageRelative,('0'*64),$null)} 'manifest hash'
    $copyRelative=$runRelative+'\corrupt-package'
    Copy-Item -LiteralPath (Join-Path $root $PreparedPackageRelative) -Destination (Join-Path $root $copyRelative) -Recurse
    $copy=[DqixSymbolLibrary]::new($root,$copyRelative,$seal.ManifestSHA256,$null)
    $png=Join-Path (Join-Path $root $copyRelative) $copy.Manifest.Entries[0].Contexts[0].Png
    [IO.File]::WriteAllBytes($png,[byte[]]@(0,1,2))
    Reject 'Corruption in an isolated package copy blocks actual preview' {$copy.ReadNative('windata3-v000','main-topmenu-vocation-cursor42-loaded',$false)} 'PNG hash'
    Reject 'Corruption in an isolated package copy blocks actual export' {$copy.Export($picks,"$run\exports",$false)} 'PNG hash'
    $context=$library.Manifest.Entries[0].Contexts[0];$context.Bank=6
    Reject 'Actual wrong bank cannot reuse source-bound proof' {$library.ReadNative('windata3-v000',$context.Id,$false)} 'evidence does not bind'
    $context.Bank=7
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    $textures=$startup.Library
    $viewer=[DqixTextureViewer]::new($textures,"$run\selections")
    $viewer.FontWorkspace=$root;$viewer.SymbolWorkspace=$root;$viewer.SymbolPackageRelative=$PreparedPackageRelative;$viewer.SymbolManifestSHA256=$seal.ManifestSHA256;$viewer.SuppressErrorDialogs=$true
    if($startup.Maps.Count){$viewer.AttachMaps($startup.Maps)}
    Assert 'Actual Symbols package remains lazy during verified native bootstrap' ($null -eq $viewer.SymbolBrowser)
    foreach($section in @('Sprites','Maps','Models','Fonts','Symbols','Textures')){
        $viewer.NavigateTo($section);Assert "Actual hidden section navigation $section" ($viewer.ActiveSection -eq $section)
    }
    $viewer.NavigateTo('Symbols');$viewer.SymbolBrowser.SelectEntry('windata3-v000');$viewer.SymbolBrowser.SelectContext('main-topmenu-vocation-cursor42-loaded');$viewer.SymbolBrowser.SetSelected('windata3-v000','main-topmenu-vocation-cursor42-loaded',$true)
    $viewer.NavigateTo('Fonts');$viewer.NavigateTo('Textures');$viewer.NavigateTo('Symbols')
    Assert 'Actual symbol picks/context survive navigation without touching canonical basket' ($viewer.SymbolBrowser.SelectionCount -eq 1 -and $viewer.SymbolBrowser.CurrentContextId -eq 'main-topmenu-vocation-cursor42-loaded' -and $viewer.Selection.Count -eq 0)
    foreach($path in $sourceHashes.Keys){Assert "Approved source/evidence unchanged after integration: $path" ([DqixSymbolLibrary]::Hash((Join-Path $root $path)) -ieq $sourceHashes[$path])}
    Assert 'Original approved adapter manifest unchanged' ([DqixSymbolLibrary]::Hash($approvedPath) -ieq $ApprovedManifestSHA256)
    $helpers=[ordered]@{}
    foreach($name in @('DqixSymbols.cs','DqixPaletteContexts.cs','Build-DqixSymbolLibrary.ps1','Initialize-DqixSymbolsHelpers.ps1','Test-DqixSymbolEvidenceIntegration.ps1','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','Initialize-DqixViewerStartup.ps1','Start-DqixTextureViewer.ps1')){$helpers[$name]=(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }))).Hash}
    Write-Json "$run\completion.json" ([ordered]@{Status='passed-actual-approved-main-context';Assertions=$checks.Count;IndependentRgbaPixels=$pixels;ResolverRgbaComparisons=$resolverPixels;ResolverValidationReceipt=$resolverReceiptRelative;ResolverValidationReceiptSHA256=$resolverReceiptSHA256;ExternallyApprovedResolverBindingSHA256=$ApprovedResolverBindingSHA256;VerifiedMainVocationIdentities=13;UnresolvedBattleIdentities=40;PendingSubVocationContexts=13;SourceIdentities=53;OriginalApprovedManifestSHA256=$ApprovedManifestSHA256;PreparedPackageRelative=$PreparedPackageRelative;PreparedManifestSHA256=$seal.ManifestSHA256;ActualExportRelative=$out.Substring($root.Length+1);AllIdentityExportRelative=$allOutput.Substring($root.Length+1);AllIdentitiesExported=53;MetadataOnlyExportIdentities=40;Checks=$checks.ToArray();ProtectedInputHashes=$sourceHashes;HelperHashes=$helpers;SyntheticFixture=$false;ComputeBindingIsNativeProof=$false;NativeReplacementReady=$false;CheckpointActivated=$false;OwnerRestarted=$false;VisibleUiLaunched=$false;RomWritten=$false;NativeConsumerProofEvidence=$receiptFile.Path;SecondRealConsumerClaimed=$false})
    [pscustomobject]@{Status='passed-actual-approved-main-context';Assertions=$checks.Count;Run=$run;PreparedPackageRelative=$PreparedPackageRelative;ManifestSHA256=$seal.ManifestSHA256}
}finally{
    if($null -ne $viewer){$viewer.Dispose()}
    if($null -ne $textures){$textures.Catalog.Dispose()}
    if($null -ne $browser){$browser.Dispose()}
}
