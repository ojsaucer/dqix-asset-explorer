<#
.SYNOPSIS
Builds the read-only area-model <-> map-file association manifest from BMDJ declarations.
.DESCRIPTION
Reads every UNPACKED data map archive pair (or an -Areas subset) and records, per area:
BMBL groups and shared banks, BMDJ script declarations with per-record kind/flags/mask,
stored member and companion identities (NARC index/offset/length plus stored and decoded
SHA256), placement records, unattached stored models and the mirrored loader blockers.
Also builds an inverted decoded-SHA256 -> map-file index so cross-archive/shared models
and undeclared members stay explicit. Hash-receipted per-area slices permit bounded
viewer inspection. Read-only: no original archive, inventory or cache
file is written; every surveyed archive is re-hashed before the manifest is declared
complete. The declaration rules mirror DqixAreaScenes.Load (same decomp pin); conversion,
assembly and placement transforms are deliberately out of scope.
#>
[CmdletBinding()]
param(
    [string]$UnpackedDirectory,
    [string]$OutputDirectory,
    [string[]]$Areas=@()
)
if(!$UnpackedDirectory){$UnpackedDirectory=(Join-Path $PSScriptRoot 'UNPACKED')}
if(!$OutputDirectory){$OutputDirectory=(Join-Path $PSScriptRoot 'AREA_MODEL_MANIFEST')}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$unpacked=(Resolve-Path -LiteralPath $UnpackedDirectory).Path.TrimEnd('\')
$mapRoot=Join-Path $unpacked 'data\data\map'
$mapRootRelative='UNPACKED/data/data/map'
function ConvertTo-ManifestMapPath([string]$Path){ if(!$Path){return ''}; return $mapRootRelative+'/'+[IO.Path]::GetFileName($Path) }
if(!(Test-Path -LiteralPath $mapRoot -PathType Container)){throw 'Unpacked map directory is missing.'}
$output=[IO.Path]::GetFullPath($OutputDirectory)
if($output.StartsWith($unpacked+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Manifest output cannot be inside the unpacked original inputs.'}
if(Test-Path -LiteralPath $output){throw 'Use a fresh manifest output directory.'}
[void][IO.Directory]::CreateDirectory($output)
[IO.File]::WriteAllText((Join-Path $output 'INCOMPLETE.txt'),'Manifest build incomplete; do not consume.')
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths @("$PSScriptRoot\..\src\DqixDesktop\Maps\DqixAreaModelManifest.cs")

function Get-ManifestIdentity($identity){
    if($null -eq $identity){return $null}
    return [ordered]@{Name=$identity.Name;Index=$identity.Index;Offset=$identity.Offset;StoredLength=$identity.StoredLength;StoredSHA256=$identity.StoredHash;DecodedSHA256=$identity.NativeHash;Signature=$identity.Signature}
}
function Add-ManifestModelFile($indexEntry,$area,$memberName,$status,$group,$script,$unavailable){
    $key=$area+'|'+$memberName
    $file=$null
    if(!$indexEntry.MapFiles.TryGetValue($key,[ref]$file)){
        $file=[ordered]@{Area=$area;MemberName=$memberName;Status=$status;Unavailable=$unavailable;Groups=[Collections.Generic.List[string]]::new();Scripts=[Collections.Generic.List[string]]::new()}
        $indexEntry.MapFiles.Add($key,$file)
    }
    if($group -and !$file.Groups.Contains($group)){$file.Groups.Add($group)}
    if($script -and !$file.Scripts.Contains($script)){$file.Scripts.Add($script)}
}
function Convert-ManifestArea($area,$amblPath,$ambl,$amdjPath,$amdj,$result){
    $scripts=[Collections.Generic.List[object]]::new()
    foreach($s in $result.Scripts){
        $placements=[Collections.Generic.List[object]]::new()
        foreach($p in $s.Placements){$placements.Add([ordered]@{Key=$p.Key;Resource=$p.Resource;ResourceName=$p.ResourceName;Parent=$p.Parent;Flags=$p.Flags;X=$p.X;Y=$p.Y;Z=$p.Z})}
        $scripts.Add([ordered]@{Name=$s.Name;SHA256=$s.MemberSHA256;MatchedGroups=@($s.MatchedGroups);Names=@($s.Names);PlacementCount=$s.Placements.Count;Placements=@($placements);Blockers=@($s.Blockers)})
    }
    $declarationEntries=[Collections.Generic.List[object]]::new()
    $models=0;$packages=0;$collisions=0;$missing=0;$unavailable=0;$placementLinks=0
    foreach($d in $result.Declarations){
        $placementLinks+=$d.PlacementKeys.Count
        if($d.Kind -ceq 'model'){$models++}elseif($d.Kind -ceq 'package'){$packages++}else{$collisions++}
        if($d.Kind -cne 'collision' -and $null -eq $d.Model){$missing++}
        if($d.Unavailable){$unavailable++}
        $companions=[Collections.Generic.List[object]]::new()
        foreach($c in $d.Companions){
            $companions.Add([ordered]@{Extension=$c.Extension;Flag=$c.Flag;Slot=$c.Slot;Stored=($null -ne $c.Member);Index=$(if($c.Member){$c.Member.Index}else{$null});StoredSHA256=$(if($c.Member){$c.Member.StoredHash}else{$null});DecodedSHA256=$(if($c.Member){$c.Member.NativeHash}else{$null});Signature=$(if($c.Member){$c.Member.Signature}else{$null})})
        }
        $declarationEntries.Add([ordered]@{
            Group=$d.Group;Script=$d.Script;Key=$d.Key;Name=$d.Name;Kind=$d.Kind;Flags=$d.Flags;Mask=$d.Mask
            Member=(Get-ManifestIdentity $d.Model);NativeModelValid=$d.NativeModelValid
            Unavailable=$(if($d.Unavailable){$d.Unavailable}else{$null})
            PlacementKeys=@($d.PlacementKeys);Companions=@($companions)
        })
    }
    $unattached=[Collections.Generic.List[object]]::new()
    foreach($u in $result.Unattached){$unattached.Add((Get-ManifestIdentity $u))}
    $banks=[Collections.Generic.List[object]]::new()
    foreach($b in $result.Banks){
        $banks.Add([ordered]@{Name=$b.Name;StoredName=$(if($b.StoredName){$b.StoredName}else{$b.Name});Aliased=$b.Aliased;Stored=($null -ne $b.Member);Index=$(if($b.Member){$b.Member.Index}else{$null});StoredSHA256=$(if($b.Member){$b.Member.StoredHash}else{$null});DecodedSHA256=$(if($b.Member){$b.Member.NativeHash}else{$null});Signature=$(if($b.Member){$b.Member.Signature}else{$null})})
    }
    $matchedScripts=0;$stored=0;$scriptCount=0
    foreach($s in $result.Scripts){if($s.Matched){$matchedScripts++}}
    foreach($m in $amdj.Members.Values){
        if($m.Name.EndsWith('.nsbmd',[StringComparison]::Ordinal)){$stored++}
        if($m.Name.EndsWith('.bmdj',[StringComparison]::Ordinal)){$scriptCount++}
    }
    return [ordered]@{
        Area=$area;AmblPath=(ConvertTo-ManifestMapPath $amblPath);AmdjPath=(ConvertTo-ManifestMapPath $amdjPath)
        AmblSHA256=$(if($ambl){$ambl.SHA256}else{$null});AmdjSHA256=$amdj.SHA256
        Supported=$result.Supported
        Groups=@($result.Groups|ForEach-Object{[ordered]@{Name=$_.Name;X=$_.X;Y=$_.Y;Z=$_.Z;Scripts=@($_.Scripts)}})
        Banks=@($banks)
        Scripts=@($scripts)
        Declarations=@($declarationEntries)
        Unattached=@($unattached)
        Blockers=@($result.Blockers)
        Counts=[ordered]@{
            BmdjScripts=$scriptCount;MatchedScripts=$matchedScripts
            Declarations=$result.Declarations.Count;Models=$models;Packages=$packages;Collisions=$collisions
            MissingModelMembers=$missing;UnavailableRecords=$unavailable;PlacementLinks=$placementLinks
            Placements6F=$result.Placements6F;PlacementPairs73=$result.PlacementPairs73;PlacementTotal=$result.PlacementTotal
            StoredModels=$stored;UnattachedModels=$result.Unattached.Count
        }
    }
}

$token=[Threading.CancellationToken]::None
$allAmdj=@(Get-ChildItem -LiteralPath $mapRoot -File -Filter '*.amdj'|ForEach-Object {$_.BaseName})
[Array]::Sort($allAmdj,[StringComparer]::Ordinal)
$allAmbl=@(Get-ChildItem -LiteralPath $mapRoot -File -Filter '*.ambl'|ForEach-Object {$_.BaseName})
[Array]::Sort($allAmbl,[StringComparer]::Ordinal)
if($allAmdj.Count -le 0 -or $allAmdj.Count -gt 2000){throw 'Area discovery bounds.'}
$unpairedAmdj=@($allAmdj|Where-Object {$allAmbl -cnotcontains $_})
$unpairedAmbl=@($allAmbl|Where-Object {$allAmdj -cnotcontains $_})
$amdjNames=$allAmdj
if($Areas.Count -gt 0){
    $selected=[string[]]@($Areas|Sort-Object -Unique)
    foreach($a in $selected){if($amdjNames -cnotcontains $a){throw "Requested area is not a stored .amdj archive: $a"}}
    $amdjNames=$selected
}

$areasList=[Collections.Generic.List[object]]::new()
$modelIndex=[Collections.Generic.Dictionary[string,object]]::new()
$receipts=[Collections.Generic.List[object]]::new()
$blockedNames=[Collections.Generic.List[string]]::new()
$sharedAmblPairs=[Collections.Generic.List[object]]::new()
foreach($area in $amdjNames){
    $amdjPath=Join-Path $mapRoot ($area+'.amdj')
    $directAmblPath=Join-Path $mapRoot ($area+'.ambl')
    $amblPath=$directAmblPath
    $amdj=$null
    try{$amdj=[DqixAreaScenes]::ReadArchive($amdjPath,$token)}
    catch{
        $reason='AMDJ unavailable: '+$_.Exception.Message
        $blockedNames.Add($area)
        $areasList.Add([ordered]@{Area=$area;AmblPath=(ConvertTo-ManifestMapPath $amblPath);AmdjPath=(ConvertTo-ManifestMapPath $amdjPath);AmblSHA256=$null;AmdjSHA256=$null;Supported=$false;
            Groups=@();Banks=@();Scripts=@();Declarations=@();Unattached=@();Blockers=@($reason);Counts=$null})
        continue
    }
    $receipts.Add([pscustomobject]@{Path=$amdj.Path;SHA256=$amdj.SHA256})
    $ambl=$null;$amblReason=$null
    try{$resolved=[DqixAreaScenes]::ResolveAmblPath($mapRoot,$area,$token)}
    catch{$resolved=$null;$amblReason='AMBL companion selection unavailable: '+$_.Exception.Message}
    if($resolved){
        $amblPath=$resolved
        try{$ambl=[DqixAreaScenes]::ReadArchive($amblPath,$token);$receipts.Add([pscustomobject]@{Path=$ambl.Path;SHA256=$ambl.SHA256})}
        catch{$amblReason='AMBL companion archive unavailable: '+$_.Exception.Message}
        if($ambl -and $amblPath -cne $directAmblPath){$sharedAmblPairs.Add([ordered]@{Area=$area;AmblPath=(ConvertTo-ManifestMapPath $amblPath);AmblSHA256=$ambl.SHA256})}
    }elseif(!$amblReason){$amblReason='No .ambl companion archive; BMBL groups cannot select BMDJ scripts.'}
    if($null -eq $ambl){$ambl=[DqixAreaScenes+Archive]::new()}
    $result=[DqixAreaModelManifest]::Analyze($ambl,$amdj,$token)
    if($amblReason){$result.Blockers.Insert(0,$amblReason)}
    if(!$result.Supported){$blockedNames.Add($area)}
    $areasList.Add((Convert-ManifestArea $area $amblPath $ambl $amdjPath $amdj $result))
    foreach($d in $result.Declarations){
        if($null -eq $d.Model){continue}
        $hash=$d.Model.NativeHash
        $indexEntry=$null
        if(!$modelIndex.TryGetValue($hash,[ref]$indexEntry)){
            $indexEntry=[ordered]@{DecodedSHA256=$hash;Names=[Collections.Generic.List[string]]::new();MapFiles=[Collections.Generic.Dictionary[string,object]]::new()}
            $modelIndex.Add($hash,$indexEntry)
        }
        if(!$indexEntry.Names.Contains($d.Name)){$indexEntry.Names.Add($d.Name)}
        Add-ManifestModelFile $indexEntry $area $d.Model.Name 'declared' $d.Group $d.Script ($null -ne $d.Unavailable)
    }
    foreach($u in $result.Unattached){
        $hash=$u.NativeHash
        $indexEntry=$null
        if(!$modelIndex.TryGetValue($hash,[ref]$indexEntry)){
            $indexEntry=[ordered]@{DecodedSHA256=$hash;Names=[Collections.Generic.List[string]]::new();MapFiles=[Collections.Generic.Dictionary[string,object]]::new()}
            $modelIndex.Add($hash,$indexEntry)
        }
        $stem=$u.Name.Substring(0,$u.Name.Length-6)
        if(!$indexEntry.Names.Contains($stem)){$indexEntry.Names.Add($stem)}
        $status=$(if($result.Supported){'unattached'}else{'blocked'})
        Add-ManifestModelFile $indexEntry $area $u.Name $status $null $null $false
    }
}

# Re-verify every surveyed archive still matches the hash recorded when it was parsed.
foreach($receipt in $receipts){
    if((Get-FileHash -LiteralPath $receipt.Path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $receipt.SHA256){
        throw "Source archive changed during manifest build: $($receipt.Path)"
    }
}

$supportedAreas=0;$declarations=0;$models=0;$packages=0;$collisions=0;$missing=0;$unavailableRecords=0
$storedModels=0;$unattachedModels=0;$declaredStoredModels=0;$placements6F=0;$placementPairs73=0
foreach($entry in $areasList){
    if($entry.Supported){$supportedAreas++}
    if($null -eq $entry.Counts){continue}
    $declarations+=$entry.Counts.Declarations;$models+=$entry.Counts.Models;$packages+=$entry.Counts.Packages;$collisions+=$entry.Counts.Collisions
    $missing+=$entry.Counts.MissingModelMembers;$unavailableRecords+=$entry.Counts.UnavailableRecords
    $storedModels+=$entry.Counts.StoredModels;$unattachedModels+=$entry.Counts.UnattachedModels
    $declaredStoredModels+=($entry.Counts.Models+$entry.Counts.Packages-$entry.Counts.MissingModelMembers)
    $placements6F+=$entry.Counts.Placements6F;$placementPairs73+=$entry.Counts.PlacementPairs73
}
$sharedModelHashes=0
foreach($indexEntry in $modelIndex.Values){
    $areas=@($indexEntry.MapFiles.Values|ForEach-Object {$_.Area}|Sort-Object -Unique)
    if($areas.Count -gt 1){$sharedModelHashes++}
}
# Bounded, independently readable area slices for the viewer. The full manifest
# remains the survey authority; these slices expose the same entries without a
# 24 MB JSON parse on the UI thread. Include every map-file occurrence for each
# decoded hash, so shared models are never inferred from similar names.
$areaDirectory=Join-Path $output 'areas'
[void][IO.Directory]::CreateDirectory($areaDirectory)
$areaFiles=[ordered]@{}
foreach($entry in $areasList){
    $area=[string]$entry.Area
    if($area -cnotmatch '^[A-Za-z0-9_]+$'){throw "Unsafe area manifest filename: $area"}
    $hashes=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($d in $entry.Declarations){if($d.Member){[void]$hashes.Add($d.Member.DecodedSHA256)}}
    foreach($u in $entry.Unattached){[void]$hashes.Add($u.DecodedSHA256)}
    $matches=[Collections.Generic.List[object]]::new()
    foreach($hash in $hashes){
        $indexed=$modelIndex[$hash]
        $matches.Add([ordered]@{DecodedSHA256=$hash;Names=@($indexed.Names);MapFiles=@($indexed.MapFiles.Values)})
    }
    $slice=[ordered]@{SchemaVersion=1;Version=[DqixAreaModelManifest]::Version;AssociationBasis=[DqixAreaModelManifest]::AssociationBasis
        Area=$entry;ModelIndex=@($matches|Sort-Object -Property @{Expression={$_.DecodedSHA256}})}
    $file=Join-Path $areaDirectory ($area+'.json')
    [IO.File]::WriteAllText($file,($slice|ConvertTo-Json -Depth 12),[Text.Encoding]::UTF8)
    $areaFiles[$area]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
}
$manifest=[ordered]@{
    SchemaVersion=1
    Version=[DqixAreaModelManifest]::Version
    DecompCommit='0b28ea8118a11dec15116562829e2c09aa3bcc5f'
    AssociationBasis=[DqixAreaModelManifest]::AssociationBasis
    Sources=[ordered]@{MapRoot=$mapRootRelative;AmdjCount=$allAmdj.Count;AmblCount=$allAmbl.Count;PairedCount=($allAmdj.Count-$unpairedAmdj.Count);UnpairedAmdj=@($unpairedAmdj);UnpairedAmbl=@($unpairedAmbl);SharedAmblPairs=@($sharedAmblPairs)}
    Totals=[ordered]@{
        AreasSurveyed=$areasList.Count;SupportedAreas=$supportedAreas;BlockedAreas=($areasList.Count-$supportedAreas)
        Declarations=$declarations;DeclaredModels=$models;DeclaredPackages=$packages;DeclaredCollisions=$collisions
        MissingModelMembers=$missing;UnavailableRecords=$unavailableRecords
        Placements6F=$placements6F;PlacementPairs73=$placementPairs73;PlacementTotal=($placements6F+$placementPairs73)
        StoredModels=$storedModels;DeclaredStoredModels=$declaredStoredModels;UnattachedModels=$unattachedModels
        UniqueModelHashes=$modelIndex.Count;SharedModelHashes=$sharedModelHashes
    }
    ModelIndex=@($modelIndex.Values|Sort-Object -Property @{Expression={$_.DecodedSHA256}}|ForEach-Object{[ordered]@{DecodedSHA256=$_.DecodedSHA256;Names=@($_.Names);MapFiles=@($_.MapFiles.Values)}})
    Areas=@($areasList)
    Limitations=@(
        'Declaration scan only: conversion, geometry assembly, texture decoding and placement transforms stay in DqixAreaScenes.Load.'
        'Malformed content is recorded as blockers/unavailable records instead of aborting the survey.'
        'Ambiguous bank selection is recorded as an unavailable record (the loader raises InvalidOperationException there).'
        'Placements keep key/resource/parent/visibility/truncated position and the resolved declared name; scale and rotation arguments are validated with the loader rules but not retained.'
        'No name-similarity heuristics: cross-archive/shared members (ats_*, shared banks, .chr/.mse models) stay explicitly outside this declaration association.'
    )
}
$summary=[ordered]@{
    SchemaVersion=1;Version=[DqixAreaModelManifest]::Version;DecompCommit='0b28ea8118a11dec15116562829e2c09aa3bcc5f'
    AssociationBasis=[DqixAreaModelManifest]::AssociationBasis
    Sources=$manifest.Sources;Totals=$manifest.Totals
    BlockedAreas=@($blockedNames)
    AreaFiles=$areaFiles
    # Exact BMBL group names also permit a unique, supported minimap-zone jump
    # without reading all 669 area slices on every Maps-tab selection.
    Areas=@($areasList|ForEach-Object{[ordered]@{Area=$_.Area;Supported=$_.Supported;Counts=$_.Counts;Groups=@($_.Groups|ForEach-Object {$_.Name});Blockers=@($_.Blockers)}})
}
[IO.File]::WriteAllText((Join-Path $output 'dqix-area-model-manifest.json'),($manifest|ConvertTo-Json -Depth 12),[Text.Encoding]::UTF8)
[IO.File]::WriteAllText((Join-Path $output 'dqix-area-model-manifest-summary.json'),($summary|ConvertTo-Json -Depth 8),[Text.Encoding]::UTF8)
[IO.File]::Delete((Join-Path $output 'INCOMPLETE.txt'))
Write-Host ("Wrote area-model manifest for {0} map archives ({1} declarations, {2} unattached models, {3} blocked areas) to {4}" -f $areasList.Count,$declarations,$unattachedModels,($areasList.Count-$supportedAreas),$output)
