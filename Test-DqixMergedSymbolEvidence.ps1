<#
.SYNOPSIS
Verifies a private 13-main plus 8-battle candidate, never the older 13/40 fixture.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$PackageRelative,
    [Parameter(Mandatory=$true)][string]$ManifestSHA256,
    [Parameter(Mandatory=$true)][string]$BaselinePackageRelative,
    [Parameter(Mandatory=$true)][string]$BaselineManifestSHA256,
    [Parameter(Mandatory=$true)][string]$BattleAdapterRelative,
    [Parameter(Mandatory=$true)][string]$BattleAdapterManifestSHA256,
    [Parameter(Mandatory=$true)][string]$ProofDirectoryRelative,
    [Parameter(Mandatory=$true)][string]$ConsumerProofSHA256,
    [Parameter(Mandatory=$true)][string]$NativeInstructionsSHA256,
    [Parameter(Mandatory=$true)][string]$MergeReceiptRelative,
    [Parameter(Mandatory=$true)][string]$MergeReceiptSHA256
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use fresh Windows PowerShell -STA.'}
. "$PSScriptRoot\SymbolBattleSubsetValidation.ps1"
$root=[IO.Path]::GetFullPath($Workspace)
Initialize-SymbolBattleProofHelpers $root $ProofDirectoryRelative
$run=Join-Path $root ('TEST_SYMBOLS\merged-validation-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\exports")
$checks=[Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Value){$checks.Add(@{Test=$Name;Passed=$Value});Assert-Symbol $Value $Name}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()}
    Check $Name ($message -match $Pattern)
}
$package=[DqixSymbolLibrary]::RelativeFile($root,$PackageRelative)
$baselinePath=[DqixSymbolLibrary]::RelativeFile($root,"$BaselinePackageRelative\manifest.json")
$adapterPath=[DqixSymbolLibrary]::RelativeFile($root,"$BattleAdapterRelative\manifest.json")
Assert-SymbolHash $baselinePath $BaselineManifestSHA256;Assert-SymbolHash $adapterPath $BattleAdapterManifestSHA256
$mergePath=[DqixSymbolLibrary]::RelativeFile($root,$MergeReceiptRelative)
Assert-SymbolHash $mergePath $MergeReceiptSHA256
$merge=Read-SymbolJson $mergePath
Check 'Pinned merge receipt binds exact candidate and eight correspondence receipts' ($merge.Status -eq 'passed-additive-candidate' -and $merge.ManifestSHA256 -ieq $ManifestSHA256 -and $merge.PackageRelative -eq $PackageRelative -and $merge.ChangedSchemaReceipts.Count -eq 8)
$library=[DqixSymbolLibrary]::new($root,$PackageRelative,$ManifestSHA256,$null)
$baselineLibrary=[DqixSymbolLibrary]::new($root,$BaselinePackageRelative,$BaselineManifestSHA256,$null)
$raw=Read-SymbolJson (Join-Path $package 'manifest.json')
$baseline=Read-SymbolJson $baselinePath
$adapter=Read-SymbolJson $adapterPath
$native=Get-SymbolBattleNative $root $raw
$approval=Get-SymbolBattleApproval $root $ProofDirectoryRelative $ConsumerProofSHA256 $NativeInstructionsSHA256 $native
Check 'Merged native scope is 53 identities 21 contexts 32 unresolved, not synthetic or activated' (!$raw.SyntheticFixture -and !$raw.Activated -and $raw.Entries.Count -eq 53 -and @($raw.Entries|Where-Object {$_.Contexts.Count -eq 1}).Count -eq 21 -and @($raw.Entries|Where-Object {$_.Contexts.Count -eq 0}).Count -eq 32)
Check 'All source/evidence IDs collision-free' (@(@($raw.Sources)+@($raw.Evidence)|Group-Object {$_.Id}|Where-Object Count -ne 1).Count -eq 0)
$library.VerifyInputs()
Assert-SymbolHash (Join-Path $root $baseline.ResolverValidation.Path) $baseline.ResolverValidation.SHA256
$mainReceipt=Read-SymbolJson (Join-Path $root $baseline.ResolverValidation.Path)
$bindingPath=[DqixSymbolLibrary]::RelativeFile($root,$mainReceipt.BindingRelative)
$mapPath=[DqixSymbolLibrary]::RelativeFile($root,$mainReceipt.InputMapRelative)
Assert-SymbolHash $bindingPath $mainReceipt.BindingFileSHA256;Assert-SymbolHash $mapPath $mainReceipt.InputMapSHA256
$serializer=[Web.Script.Serialization.JavaScriptSerializer]::new();$serializer.MaxJsonLength=16*1024*1024
$binding=$serializer.Deserialize([IO.File]::ReadAllText($bindingPath),[DqixPaletteContexts+Binding])
$resources=[Collections.Generic.Dictionary[string,byte[]]]::new([StringComparer]::Ordinal)
foreach($input in (Read-SymbolJson $mapPath)){
    $path=[DqixSymbolLibrary]::RelativeFile($root,$input.Path)
    Assert-SymbolHash $path $input.SHA256;$resources.Add($input.Id,[IO.File]::ReadAllBytes($path))
}
$main=[DqixPaletteContexts]::Resolve($binding.Id,[DqixPaletteContexts+Binding[]]@($binding),$baseline.ResolverValidation.ExternallyApprovedBindingSHA256,$resources)
Check 'Main approval reused from independently pinned baseline resolver receipt' ($main.Id -eq 'main-topmenu-vocation-cursor42-loaded' -and $main.Engine -eq 'main' -and $main.Bank -eq 7 -and $main.BindingSHA256 -ieq $mainReceipt.ExternallyApprovedBindingSHA256)
$rawPixels=0;$resolverPixels=0;$nativeReads=0;$mainCount=0;$battleCount=0;$pendingSub=0
foreach($entry in $raw.Entries){
    $old=@($baseline.Entries|Where-Object Id -eq $entry.Id)[0]
    Check "$($entry.Id) canonical layout fingerprint/text identity unchanged" ($entry.LayoutFingerprint -ceq $old.LayoutFingerprint -and $entry.LayoutFingerprintData -ceq $old.LayoutFingerprintData)
    if($entry.Family -eq 'obj_bt3-en'){Assert-SymbolNativeLayout $entry $native}
    if($entry.Contexts.Count -eq 0){
        Check "$($entry.Id) explicitly unresolved, no image" (![string]::IsNullOrWhiteSpace($entry.UnresolvedReason))
        Reject "$($entry.Id) cannot borrow proven context" {$library.ReadNative($entry.Id,$main.Id,$false)} 'explicit'
        continue
    }
    $context=$entry.Contexts[0]
    $image=$library.ReadNative($entry.Id,$context.Id,$false);$nativeReads++
    $rendered=$null
    try {
        if($entry.Family -eq 'windata3'){
            $mainCount++
            $pendingSub += @($entry.PendingContexts|Where-Object Status -eq 'metadata-only-pending').Count
            Check "$($entry.Id) main PNG and proof immutable, sub context still pending" ($context.SHA256 -ceq $old.Contexts[0].SHA256 -and $context.ProofPath -ceq $old.Contexts[0].ProofPath -and $context.ProofSHA256 -ceq $old.Contexts[0].ProofSHA256 -and $entry.PendingContexts.Count -eq 1 -and $context.Id -eq $main.Id)
            Assert-SymbolHash ([DqixSymbolLibrary]::RelativeFile($root,$context.ProofPath)) $context.ProofSHA256
            $graphics=@($raw.Sources|Where-Object Id -eq $entry.Layout.GraphicsSourceId)[0]
            $palette=@($raw.Sources|Where-Object Id -eq $context.PaletteSourceId)[0]
            $graphicsBytes=[IO.File]::ReadAllBytes((Join-Path $root $graphics.Path));$paletteBytes=[IO.File]::ReadAllBytes((Join-Path $root $palette.Path))
            Check "$($entry.Id) exact native tile-group bounds" ($entry.Layout.ByteLength -eq 128 -and $entry.Layout.FirstTile -eq 40+4*$entry.Index -and $entry.Layout.TileCount -eq 4 -and $entry.Width -eq 16 -and $entry.Height -eq 16)
            $tiles=[DqixGraphics]::ReadTiles($graphicsBytes)
            $group=[DqixGraphics+Tiles]::new();$group.Bits=4;$group.Count=4;$group.Width=2;$group.Height=2;$group.Pixels=[byte[]]::new(128)
            [Array]::Copy($tiles.Pixels,[int]$entry.Layout.FirstTile*32,$group.Pixels,0,128)
            $rendered=$main.RenderTiles($group)
            for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
                $tile=[int][Math]::Floor($x/8)+2*[int][Math]::Floor($y/8)
                $offset=[int]$entry.Layout.ByteOffset+$tile*32+($y%8)*4+[int][Math]::Floor(($x%8)/2)
                $index=([int]$graphicsBytes[$offset] -shr (4*($x%2))) -band 15
                $expected=0
                if($index -ne 0){
                    $word=[BitConverter]::ToUInt16($paletteBytes,[int]$context.PaletteOffset+2*$index)
                    $r=$word -band 31;$g=($word -shr 5) -band 31;$b=($word -shr 10) -band 31
                    $expected=[Drawing.Color]::FromArgb(255,(($r -shl 3) -bor ($r -shr 2)),(($g -shl 3) -bor ($g -shr 2)),(($b -shl 3) -bor ($b -shr 2))).ToArgb()
                }
                Assert-Symbol ($image.GetPixel($x,$y).ToArgb() -eq $expected) 'Independent main raw-byte RGBA differs.'
                $rawPixels++
            }}
        }else{
            $battleCount++;$approved=$approval[[int]$entry.Index]
            Check "$($entry.Id) only approved source/index context, no semantic promotion" ($null -ne $approved -and $context.Id -eq $approved.Context.Id -and $context.Bank -eq $approved.Context.Bank -and $null -eq $entry.SemanticLabel -and $entry.PendingContexts.Count -eq 0)
            $rendered=$approved.Context.RenderTiles([BattleSubsetPixels]::Extract($native.Ncgr,$approved.Object))
            $rawPixels += [BattleSubsetPixels]::Verify($image,$native.Ncgr,$native.Nclr,$approved.Object.Selector,$context.PaletteOffset,$native.Tiles.PixelOffset)
            Check "$($entry.Id) exact original independent PNG hash and palette fingerprint" ($context.SHA256 -ieq $approved.Render.PngSHA256 -and $context.RgbaSHA256 -ieq $approved.Render.RgbaSHA256 -and $context.PaletteFingerprint -ieq $approved.Context.PaletteRangeSHA256)
        }
        for($y=0;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
            Assert-Symbol ($rendered.GetPixel($x,$y).ToArgb() -eq $image.GetPixel($x,$y).ToArgb()) 'Resolver/native PNG RGBA differs.'
            $resolverPixels++
        }}
    }finally{if($null -ne $rendered){$rendered.Dispose()};$image.Dispose()}
}
Check 'All21 actual native contexts and raw-source pixels verified' ($nativeReads -eq 21 -and $rawPixels -eq 5376 -and $resolverPixels -eq 5376 -and $mainCount -eq 13 -and $battleCount -eq 8 -and $pendingSub -eq 13)
Check 'Cell25 bank14 remains explicitly blocked' ($library.ById['obj-bt3-en-cell025'].Contexts.Length -eq 0 -and $library.ById['obj-bt3-en-cell025'].UnresolvedReason -match 'Bank14')
Reject 'Wrong candidate pin fails closed' {[DqixSymbolLibrary]::new($root,$PackageRelative,('0'*64),$null)} 'manifest hash'
Reject 'Real merged contexts require explicit approval' {[DqixSymbolLibrary]::new($root,$PackageRelative,$null,$null)} 'explicitly approved'
$browser=$null
try {
    $browser=[DqixSymbolBrowser]::new($root,$PackageRelative,$ManifestSHA256,$null)
    $browser.CreateControl()
    Check 'Hidden constructor auto-previews actual first result without creating picks' ($browser.CurrentEntryId -eq 'windata3-v000' -and $browser.CurrentContextId -eq $main.Id -and $null -ne $browser.Canvas.Image -and $browser.SelectionCount -eq 0)
    $list=$browser.Controls.Find('SymbolEntries',$true)[0]
    foreach($entry in $library.Manifest.Entries){
        $list.SelectedItem=$browser.Library.ById[$entry.Id]
        Check "$($entry.Id) actual ListBox selection fires source selection" ($browser.CurrentEntryId -eq $entry.Id -and $null -eq $browser.LastError)
        if($entry.Contexts.Length -eq 0){
            Check "$($entry.Id) actual unresolved selection has no context/image" ($null -eq $browser.CurrentContextId -and $null -eq $browser.Canvas.Image)
            $browser.SetSelected($entry.Id,[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)
        }else{
            Check "$($entry.Id) actual single-context list selection auto-previews exact RGBA" ($browser.CurrentContextId -eq $entry.Contexts[0].Id -and $null -ne $browser.Canvas.Image -and [DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image) -ieq $entry.Contexts[0].RgbaSHA256)
            $browser.SetSelected($entry.Id,$entry.Contexts[0].Id,$true)
        }
    }
    foreach($entry in $library.Manifest.Entries|Where-Object {$_.Contexts.Length -eq 1}){
        $browser.SetSharedQuery($entry.Id)
        Check "$($entry.Id) actual filter first result auto-previews without explicit SelectContext" ($browser.VisibleEntryCount -eq 1 -and $browser.CurrentEntryId -eq $entry.Id -and $browser.CurrentContextId -eq $entry.Contexts[0].Id -and [DqixSymbolLibrary]::RgbaHash($browser.Canvas.Image) -ieq $entry.Contexts[0].RgbaSHA256 -and $browser.SelectionCount -eq 53)
    }
    $browser.SetSharedQuery('no matching symbol identity')
    Check 'Empty actual filter clears image but preserves picks' ($browser.VisibleEntryCount -eq 0 -and $null -eq $browser.Canvas.Image -and $browser.SelectionCount -eq 53)
    $browser.SetSharedQuery('')
    Check 'Reset actual filter auto-loads first source with all picks retained' ($browser.CurrentEntryId -eq 'windata3-v000' -and $browser.CurrentContextId -eq $main.Id -and $browser.SelectionCount -eq 53)
    $output=$browser.ExportSelected("$run\exports")
    $metadata=Read-SymbolJson "$output\symbol-export.json";$verification=Read-SymbolJson "$output\verification.json"
    Check 'Actual browser exact export contains all53 records21 PNGs32 explicit metadata-only' ($metadata.Entries.Count -eq 53 -and @($metadata.Entries|Where-Object MetadataOnly).Count -eq 32 -and $verification.Pngs -eq 21 -and $verification.MetadataOnlyEntries -eq 32 -and !$metadata.NativeReplacementReady -and !$metadata.SyntheticFixture -and !(Test-Path "$output\INCOMPLETE.txt"))
    Check 'Exact export metadata receipt binds candidate manifest and full original layout/pending context metadata' ($verification.MetadataSHA256 -ieq [DqixSymbolLibrary]::Hash("$output\symbol-export.json") -and $metadata.ManifestSHA256 -ieq $ManifestSHA256 -and $metadata.SourceManifest.Entries.Count -eq 53 -and @($metadata.SourceManifest.Entries|Where-Object {$_.Family -eq 'windata3' -and $_.PendingContexts.Count -eq 1}).Count -eq 13)
    foreach($item in $metadata.Entries){
        $source=@($raw.Entries|Where-Object Id -eq $item.Entry.Id)[0]
        Check "$($item.Entry.Id) exported full-source canonical layout correspondence unchanged" (@($metadata.SourceManifest.Entries|Where-Object {$_.Id -eq $item.Entry.Id -and $_.LayoutFingerprintData -ceq $source.LayoutFingerprintData -and $_.LayoutFingerprint -ceq $source.LayoutFingerprint}).Count -eq 1)
        if($item.MetadataOnly){
            Check "$($item.Entry.Id) export explicit blocker no fake image/context" ($null -eq $item.OutputPng -and $null -eq $item.SelectedContext -and $item.Status -eq 'palette-unresolved-metadata-only' -and ![string]::IsNullOrWhiteSpace($item.Reason))
        }else{
            $context=$library.ById[$item.Entry.Id].Contexts[0]
            Assert-SymbolHash (Join-Path $output $item.OutputPng) $context.SHA256
            Check "$($item.Entry.Id) exported metadata selects exact approved context/binding" ($item.SelectedContext -eq $context.Id -and $item.BindingSHA256 -ieq $library.BindingSHA256($library.ById[$item.Entry.Id],$context))
        }
    }
    Reject 'Resolved identity cannot be picked as unresolved' {$browser.SetSelected('obj-bt3-en-cell021',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)} 'unresolved source'
    $browser.SetSharedQuery('obj-bt3-en-cell025')
    Reject 'Blocked bank14 cannot select adjacent approved context' {$browser.SelectContext('sub-battle-status-cell024-original-bank-loaded')} 'unavailable'
    $entry=$library.ById['obj-bt3-en-cell021'];$context=$entry.Contexts[0];$oldBank=$context.Bank
    try{$context.Bank=14;Reject 'Changed effective bank cannot reuse merged schema receipt' {$library.ReadNative($entry.Id,$context.Id,$false)} 'evidence does not bind'}finally{$context.Bank=$oldBank}
    $copyRelative=$run.Substring($root.Length+1)+'\corrupt-package'
    Copy-Item -LiteralPath $package -Destination (Join-Path $root $copyRelative) -Recurse
    $copy=[DqixSymbolLibrary]::new($root,$copyRelative,$ManifestSHA256,$null)
    [IO.File]::WriteAllBytes((Join-Path $root "$copyRelative\$($context.Png)"),[byte[]]@(0,1,2))
    Reject 'Corrupt battle PNG fails actual ReadNative' {$copy.ReadNative($entry.Id,$context.Id,$false)} 'PNG hash'
    $pick=[Collections.Generic.Dictionary[string,string]]::new();$pick.Add($entry.Id,$context.Id)
    Reject 'Corrupt battle PNG fails actual export' {$copy.Export($pick,"$run\exports",$false)} 'PNG hash'
    Remove-Item -LiteralPath (Join-Path $root $copyRelative) -Recurse -Force
    foreach($path in $merge.ProtectedInputHashes.Keys){Assert-SymbolHash $path $merge.ProtectedInputHashes[$path]}
    Assert-SymbolHash $baselinePath $BaselineManifestSHA256;Assert-SymbolHash $adapterPath $BattleAdapterManifestSHA256
    $library.VerifyInputs()
    $helpers=@{}
    foreach($name in @('DqixSymbols.cs','DqixPaletteContexts.cs','Initialize-DqixSymbolsHelpers.ps1','Build-DqixSymbolLibrary.ps1','Merge-DqixSymbolBattleSubset.ps1','SymbolBattleSubsetValidation.ps1','Test-DqixMergedSymbolEvidence.ps1')){$helpers[$name]=[DqixSymbolLibrary]::Hash((Join-Path $PSScriptRoot $name))}
    $exports=@{}
    foreach($file in Get-ChildItem -LiteralPath $output -File -Recurse){$exports[$file.FullName.Substring($output.Length+1)]=[DqixSymbolLibrary]::Hash($file.FullName)}
    Write-SymbolJson "$run\completion.private.json" @{Status='passed-integrated-verified-candidate';Assertions=$checks.Count;Checks=$checks.ToArray();PackageRelative=$PackageRelative;ManifestSHA256=$ManifestSHA256;SourceIdentities=53;ProvenContexts=21;UnresolvedBattleIdentities=32;PendingSubVocationContexts=13;ActualNativeReads=21;IndependentRawSourceRgbaComparisons=$rawPixels;ResolverToNativePngRgbaComparisons=$resolverPixels;ActualListSelections=53;ActualFilteredProvenPreviews=21;ExactExportRelative=$output.Substring($root.Length+1);ExportHashes=$exports;ExactExportPngs=21;ExplicitMetadataOnlyRecords=32;MergeReceiptRelative=$MergeReceiptRelative;MergeReceiptSHA256=$MergeReceiptSHA256;HelperHashes=$helpers;Activated=$false;Published=$false;NativeTraceRepeated=$false;ComputeBindingIsNativeProof=$false;VisibleUiLaunched=$false;OwnerRestarted=$false}
    [pscustomobject]@{Status='passed-integrated-verified-candidate';Assertions=$checks.Count;CompletionRelative=$run.Substring($root.Length+1)+'\completion.private.json';CompletionSHA256=[DqixSymbolLibrary]::Hash("$run\completion.private.json");ExactExportRelative=$output.Substring($root.Length+1)}
}finally{if($null -ne $browser){$browser.Dispose()}}
