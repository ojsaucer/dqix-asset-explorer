<#
.SYNOPSIS
Creates a fresh, private Symbols candidate from externally approved main and bounded battle adapters.
.DESCRIPTION
Preserves canonical original layout identities and existing main PNG/proof bytes.
Reconciles CSV/numeric native OAM fields against original NCER, resolves independently
pinned palette contexts, and verifies original-byte pixels before writing new schema
correspondence receipts. ComputeBinding is not a new native consumer proof.
Does not activate, restart, modify sources or infer semantic labels.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$BaselinePackageRelative,
    [Parameter(Mandatory=$true)][string]$BaselineManifestSHA256,
    [Parameter(Mandatory=$true)][string]$BattleAdapterRelative,
    [Parameter(Mandatory=$true)][string]$BattleAdapterManifestSHA256,
    [Parameter(Mandatory=$true)][string]$ProofDirectoryRelative,
    [Parameter(Mandatory=$true)][string]$ConsumerProofSHA256,
    [Parameter(Mandatory=$true)][string]$NativeInstructionsSHA256,
    [Parameter(Mandatory=$true)][string]$PackageRelative
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use a fresh Windows PowerShell -STA process.'}
. "$PSScriptRoot\SymbolBattleSubsetValidation.ps1"
$root=[IO.Path]::GetFullPath($Workspace)
Initialize-SymbolBattleProofHelpers $root $ProofDirectoryRelative
$baselineRoot=[DqixSymbolLibrary]::RelativeFile($root,$BaselinePackageRelative)
$adapterRoot=[DqixSymbolLibrary]::RelativeFile($root,$BattleAdapterRelative)
$baselinePath=Join-Path $baselineRoot 'manifest.json';$adapterPath=Join-Path $adapterRoot 'manifest.json'
Assert-SymbolHash $baselinePath $BaselineManifestSHA256
Assert-SymbolHash $adapterPath $BattleAdapterManifestSHA256
$baselineLibrary=[DqixSymbolLibrary]::new($root,$BaselinePackageRelative,$BaselineManifestSHA256,$null)
$adapterLibrary=[DqixSymbolLibrary]::new($root,$BattleAdapterRelative,$BattleAdapterManifestSHA256,$null)
$baselineLibrary.VerifyInputs();$adapterLibrary.VerifyInputs()
$manifest=Read-SymbolJson $baselinePath;$adapter=Read-SymbolJson $adapterPath
Assert-Symbol (!$manifest.SyntheticFixture -and !$adapter.SyntheticFixture -and $manifest.Entries.Count -eq 53 -and $adapter.Entries.Count -eq 40 -and @($manifest.Entries|Where-Object {$_.Contexts.Count -eq 1}).Count -eq 13 -and @($adapter.Entries|Where-Object {$_.Contexts.Count -eq 1}).Count -eq 8) 'Approved inputs must be bounded 13-main/8-battle packages.'
$destination=[DqixSymbolLibrary]::RelativeFile($root,$PackageRelative)
Assert-Symbol (!(Test-Path -LiteralPath $destination)) 'Candidate already exists; never overwrite.'
foreach($protected in @('UNPACKED','TEXTURE_LIBRARY_V2.work','VIEWER_USER_DATA','FONT_MASK_LIBRARY',$BaselinePackageRelative,$BattleAdapterRelative)){
    $path=[DqixSymbolLibrary]::RelativeFile($root,$protected)
    Assert-Symbol (!$destination.StartsWith($path+'\',[StringComparison]::OrdinalIgnoreCase) -and !$path.StartsWith($destination+'\',[StringComparison]::OrdinalIgnoreCase) -and $destination -ine $path) 'Candidate overlaps protected input/owner state.'
}
$native=Get-SymbolBattleNative $root $manifest
$approval=Get-SymbolBattleApproval $root $ProofDirectoryRelative $ConsumerProofSHA256 $NativeInstructionsSHA256 $native
foreach($entry in $manifest.Entries|Where-Object Family -eq 'obj_bt3-en'){Assert-SymbolNativeLayout $entry $native}
foreach($entry in $adapter.Entries){Assert-SymbolNativeLayout $entry $native}
$runRelative='TEST_SYMBOLS\merge-'+[guid]::NewGuid().ToString('N');$run=Join-Path $root $runRelative
[void][IO.Directory]::CreateDirectory("$run\proofs")
$protectedHashes=@{}
function Protect([string]$Path){
    if(!$protectedHashes.ContainsKey($Path)){$protectedHashes[$Path]=[DqixSymbolLibrary]::Hash($Path)}
}
foreach($library in @($baselineLibrary,$adapterLibrary)){
    foreach($file in @($library.Manifest.Sources)+@($library.Manifest.Evidence)){Protect ([DqixSymbolLibrary]::RelativeFile($root,$file.Path))}
    foreach($entry in $library.Manifest.Entries){foreach($context in $entry.Contexts){Protect ([DqixSymbolLibrary]::RelativeFile($root,$context.ProofPath))}}
}
foreach($folder in @($baselineRoot,$adapterRoot,(Join-Path $root $ProofDirectoryRelative),(Join-Path $root 'VIEWER_USER_DATA'))){
    if(Test-Path -LiteralPath $folder){foreach($file in Get-ChildItem -LiteralPath $folder -File -Recurse){Protect $file.FullName}}
}
foreach($row in Import-Csv (Join-Path $root "$ProofDirectoryRelative\subset-proof.private\protected-hashes.private.csv")){Assert-SymbolHash $row.Path $row.BeforeSHA256;Protect $row.Path}
foreach($file in Get-ChildItem -LiteralPath $root -File|Where-Object {$_.Extension -in @('.cs','.ps1','.cmd','.md')}){Protect $file.FullName}
$sourceMap=@{};$evidenceMap=@{}
foreach($kind in @('Sources','Evidence')){
    $map=$sourceMap;if($kind -eq 'Evidence'){$map=$evidenceMap}
    foreach($file in $adapter[$kind]){
        $same=@($manifest[$kind]|Where-Object {$_.Id -eq $file.Id -and $_.Path -eq $file.Path -and $_.SHA256 -ieq $file.SHA256})
        if($same.Count -eq 1){$map[$file.Id]=$same[0].Id;continue}
        $newId='battle-subset-'+$file.Id
        Assert-Symbol (@(@($manifest.Sources)+@($manifest.Evidence)|Where-Object Id -eq $newId).Count -eq 0) 'Merged file IDs collide.'
        $map[$file.Id]=$newId;$file.Id=$newId;$manifest[$kind]=@($manifest[$kind])+@($file)
    }
}
$changed=[Collections.Generic.List[object]]::new();$pixels=0
foreach($entry in $manifest.Entries){
    if($entry.Family -ne 'obj_bt3-en'){continue}
    $addition=@($adapter.Entries|Where-Object Id -eq $entry.Id)
    Assert-Symbol ($addition.Count -eq 1 -and $addition[0].Index -eq $entry.Index) 'Only matching original source identity can be joined.'
    $addition=$addition[0]
    if(!$approval.ContainsKey([int]$entry.Index)){
        Assert-Symbol ($addition.Contexts.Count -eq 0 -and $entry.Contexts.Count -eq 0) 'Unapproved battle context cannot be merged.'
        $entry.UnresolvedReason=$addition.UnresolvedReason
        $entry.PendingContexts[0].MissingContract=$addition.UnresolvedReason
        continue
    }
    Assert-Symbol ($entry.Contexts.Count -eq 0 -and $addition.Contexts.Count -eq 1) 'Additive merge cannot replace contexts.'
    $context=$addition.Contexts[0];$approved=$approval[[int]$entry.Index]
    Assert-Symbol ($context.Id -eq $approved.Context.Id -and $context.Bank -eq $approved.Context.Bank -and $context.PaletteFingerprint -ieq $approved.Context.PaletteRangeSHA256 -and $context.PaletteOffset -eq [int]$approved.Render.PaletteOffset) 'Adapter context does not equal approved subset.'
    $image=$adapterLibrary.ReadNative($entry.Id,$context.Id,$false)
    $rendered=$approved.Context.RenderTiles([BattleSubsetPixels]::Extract($native.Ncgr,$approved.Object))
    try {
        $pixels += [BattleSubsetPixels]::Verify($image,$native.Ncgr,$native.Nclr,$approved.Object.Selector,$context.PaletteOffset,$native.Tiles.PixelOffset)
        Assert-Symbol ([DqixSymbolLibrary]::RgbaHash($rendered) -ieq $context.RgbaSHA256 -and [DqixSymbolLibrary]::RgbaHash($image) -ieq $approved.Render.RgbaSHA256 -and $context.SHA256 -ieq $approved.Render.PngSHA256) 'Original geometry/resolver/PNG pixels differ.'
    }finally{$image.Dispose();$rendered.Dispose()}
    $oldReceipt=$context.ProofPath;$oldPin=$context.ProofSHA256
    $context.Png=$BattleAdapterRelative+'\'+$context.Png
    $context.PaletteSourceId=$sourceMap[$context.PaletteSourceId]
    $context.PaletteSourceIds=@($context.PaletteSourceIds|ForEach-Object {$sourceMap[$_]})
    $context.EvidenceIds=@($context.EvidenceIds|ForEach-Object {$evidenceMap[$_]})
    $consumer=Read-SymbolLayoutText $context.ConsumerProof
    $consumer.ConsumerEvidenceId=$evidenceMap[$consumer.ConsumerEvidenceId]
    $context.ConsumerProof=[Web.Script.Serialization.JavaScriptSerializer]::new().Serialize($consumer)
    $entry.SourceIds=@($entry.SourceIds)+@($addition.SourceIds|ForEach-Object {$sourceMap[$_]}|Where-Object {$_ -notin $entry.SourceIds})
    $context.ProofPath=$runRelative+'\proofs\'+$entry.Id+'.json'
    $entry.Contexts=@($context);$entry.PendingContexts=@();$entry.UnresolvedReason=$addition.UnresolvedReason
    $entry.SemanticLabel=$null
    $changed.Add(@{EntryId=$entry.Id;OriginalAdapterProofPath=$oldReceipt;OriginalAdapterProofSHA256=$oldPin;CanonicalLayoutFingerprint=$entry.LayoutFingerprint;ContextId=$context.Id;ProofPath=$context.ProofPath})
}
Assert-Symbol ($changed.Count -eq 8 -and $pixels -eq 2048) 'Only eight independently checked contexts can be added.'
$manifest.Producer='Merge-DqixSymbolBattleSubset; externally approved adapters; native layout reconciliation; existing resolver and independent raw pixels'
$manifest.Coverage='53 identities;13 main vocation plus8 bounded original-bank-loaded sub battle status contexts;32 battle unresolved;13 separate sub vocation pending. Cell25 bank14 blocked; cell29 has no certified semantics; no all-state fade proof.'
$manifest.PrivateOnly=$true;$manifest.StaticOnly=$true;$manifest.Activated=$false;$manifest.Published=$false
$manifest.BattleSubsetIntegration=@{BaselineManifestSHA256=$BaselineManifestSHA256;BattleAdapterManifestSHA256=$BattleAdapterManifestSHA256;ConsumerProofSHA256=$ConsumerProofSHA256;NativeInstructionsSHA256=$NativeInstructionsSHA256;ProofDirectoryRelative=$ProofDirectoryRelative;SchemaCorrespondenceOnly=$true;CanonicalLayoutsPreserved=$true;NativeTraceRepeated=$false}
$serializer=[Web.Script.Serialization.JavaScriptSerializer]::new();$serializer.MaxJsonLength=16*1024*1024
$typed=$serializer.Deserialize(($manifest|ConvertTo-Json -Depth 60),[DqixSymbolManifest])
foreach($change in $changed){
    $entry=@($typed.Entries|Where-Object Id -eq $change.EntryId)[0];$context=$entry.Contexts[0]
    $change.BindingSHA256=[DqixSymbolLibrary]::ComputeBinding($typed,$entry,$context)
    $receipt=@{SchemaVersion=1;Kind='independent-symbol-pixel-proof';EntryId=$entry.Id;ContextId=$context.Id;SyntheticFixture=$false;BindingSHA256=$change.BindingSHA256;IndependentPixelChecks=256;ConsumerProofSHA256=$ConsumerProofSHA256;NativeInstructionsSHA256=$NativeInstructionsSHA256;SchemaCorrespondenceOnly=$true;CanonicalLayoutFingerprint=$entry.LayoutFingerprint;OriginalAdapterProofPath=$change.OriginalAdapterProofPath;OriginalAdapterProofSHA256=$change.OriginalAdapterProofSHA256}
    Write-SymbolJson (Join-Path $root $change.ProofPath) $receipt
    $raw=@($manifest.Entries|Where-Object Id -eq $entry.Id)[0]
    $raw.Contexts[0].ProofSHA256=[DqixSymbolLibrary]::Hash((Join-Path $root $change.ProofPath))
}
foreach($entry in $manifest.Entries|Where-Object Family -eq 'windata3'){
    $old=@($baselineLibrary.Manifest.Entries|Where-Object Id -eq $entry.Id)[0]
    $new=@($typed.Entries|Where-Object Id -eq $entry.Id)[0]
    Assert-Symbol ([DqixSymbolLibrary]::ComputeBinding($typed,$new,$new.Contexts[0]) -ieq $baselineLibrary.BindingSHA256($old,$old.Contexts[0])) 'Main schema binding must remain unchanged.'
    $entry.Contexts[0].Png=$BaselinePackageRelative+'\'+$entry.Contexts[0].Png
}
$inputRelative=$runRelative+'\merged-builder-input.json'
Write-SymbolJson (Join-Path $root $inputRelative) $manifest
$proofHelperRoot=Join-Path $root $ProofDirectoryRelative
$proofParser=Join-Path (Split-Path (Split-Path $proofHelperRoot -Parent) -Parent) 'UI-symbolpalette-20261014\SymbolPaletteProof.cs'
$seal=& "$PSScriptRoot\Build-DqixSymbolLibrary.ps1" -Workspace $root -SourceEvidenceManifestRelative $inputRelative -SourceEvidenceManifestSHA256 ([DqixSymbolLibrary]::Hash((Join-Path $root $inputRelative))) -PackageRelative $PackageRelative -AdditionalHelperPaths @($proofParser,(Join-Path $proofHelperRoot 'BattleSubsetPixels.cs'))
Assert-Symbol ($seal.Entries -eq 53 -and $seal.Contexts -eq 21) 'Candidate scope differs.'
foreach($path in $protectedHashes.Keys){Assert-SymbolHash $path $protectedHashes[$path]}
Write-SymbolJson "$run\merge-receipt.private.json" @{Status='passed-additive-candidate';PackageRelative=$PackageRelative;ManifestSHA256=$seal.ManifestSHA256;IndependentBattleRgbaComparisons=$pixels;ChangedSchemaReceipts=$changed.ToArray();ProtectedInputHashes=$protectedHashes;Activated=$false;Published=$false}
[pscustomobject]@{PackageRelative=$PackageRelative;ManifestSHA256=$seal.ManifestSHA256;MergeReceiptRelative=$runRelative+'\merge-receipt.private.json';MergeReceiptSHA256=[DqixSymbolLibrary]::Hash("$run\merge-receipt.private.json")}
