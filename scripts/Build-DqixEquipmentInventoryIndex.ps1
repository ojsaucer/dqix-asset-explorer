[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RuntimePath,
    [Parameter(Mandatory=$true)][string]$MemberInventoryPath,
    [Parameter(Mandatory=$true)][string]$NatPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
function HashText([string]$Text){$sha=[Security.Cryptography.SHA256]::Create();try{$b=[Text.Encoding]::UTF8.GetBytes($Text);return (-join ($sha.ComputeHash($b)|% ToString x2))}finally{$sha.Dispose()}}
$runtime=Get-Content $RuntimePath -Raw|ConvertFrom-Json
$members=Get-Content $MemberInventoryPath -Raw|ConvertFrom-Json
$nat=Get-Content $NatPath -Raw|ConvertFrom-Json
$rows=[Collections.Generic.List[object]]::new()
$memberByName=@{}
foreach($m in $members){$memberByName[$m.memberName]=$m}
foreach($r in $runtime.rows){
    foreach($path in $r.paths){
        $m=$memberByName[$path]
        $sourceKey="runtime|$($r.slot)|$($r.kind)|$path|$($m.memberSourceHash)"
        $rows.Add([ordered]@{
            rowId='sha256:'+ (HashText $sourceKey); displayName=$r.visibleItem; candidateKind='trace-only'
            semantic=[ordered]@{slot=$r.slot;status='candidate';numericKind=$r.kind;appearanceIndex=$null;recordIndex=$null;confidence='medium'}
            nat=$null
            runtime=@([ordered]@{traceId=$sourceKey;stateHash=$null;itemLabel=$r.visibleItem;partyIndex=0;kind=$r.kind;entryPointer=$null;entryOffset18=$r.field;generatedResourcePath=$path;objectIndex=$r.party0ObjectIndex;beforeAfter='changed';traceStatus='observed'})
            gp2=@([ordered]@{archivePath='files/data/pack_lv5/'+$m.archive;archiveSha256=$m.archiveSourceHash;memberName=$m.memberName;memberSha256=$m.memberSourceHash;nativeSignature=$m.nativeSignature;memberOffset=$null;memberLength=$m.memberBytes})
            rendering=[ordered]@{threeDStatus=if($m.nativeSignature -eq 'BMD0'){'unknown'}else{'unknown'};nativeSignature=$m.nativeSignature;modelReferences=@();textureReferences=@();skeletonId=$null;requiredBones=@();rejectionReason=$null}
            compatibility=@([ordered]@{targetSkeletonId=$null;sourceSkeletonId=$null;compatible='unknown';reason='skeleton evidence not yet joined';confidence='unknown'})
            provenance=@([ordered]@{type='runtime-trace';sourceRef='ddebugging/dqix-equipment-trace.log';sourceSha256=$null;observedAt=$null;claim='Visible item generated this resource path.';status='candidate'})
        })
    }
}
foreach($m in $members){
    $key="gp2|$($m.archive)|$($m.memberName)|$($m.memberSourceHash)"
    $rows.Add([ordered]@{rowId='sha256:'+(HashText $key);displayName=$null;candidateKind='resource';semantic=[ordered]@{slot='unknown';status='unknown';numericKind=$null;appearanceIndex=$null;recordIndex=$null;confidence='unknown'};nat=$null;runtime=@();gp2=@([ordered]@{archivePath='files/data/pack_lv5/'+$m.archive;archiveSha256=$m.archiveSourceHash;memberName=$m.memberName;memberSha256=$m.memberSourceHash;nativeSignature=$m.nativeSignature;memberOffset=$null;memberLength=$m.memberBytes});rendering=[ordered]@{threeDStatus='unknown';nativeSignature=$m.nativeSignature;modelReferences=@();textureReferences=@();skeletonId=$null;requiredBones=@();rejectionReason=$null};compatibility=@();provenance=@([ordered]@{type='gp2-member';sourceRef=$m.archive+'/'+$m.memberName;sourceSha256=$m.memberSourceHash;observedAt=$null;claim='Exact extracted archive member.';status='proven'})})
}
foreach($n in $nat.records){$key="nat|$($nat.memberSHA256)|$($n.recordIndex)";$rows.Add([ordered]@{rowId='sha256:'+(HashText $key);displayName=$null;candidateKind='item';semantic=[ordered]@{slot='unknown';status='unknown';numericKind=$null;appearanceIndex=$null;recordIndex=$n.recordIndex;confidence='structural'};nat=[ordered]@{archivePath='files/data/prm/itemdt.gp2';memberName=$nat.member;memberSha256=$nat.memberSHA256;recordIndex=$n.recordIndex;recordOffset=$n.byteOffset;recordLength=32;rawWordsLE=$n.words;keyWordOffset=$null;categoryWordOffset=$null;structuralStatus='record-boundary'};runtime=@();gp2=@();rendering=[ordered]@{threeDStatus='unknown';nativeSignature='unknown';modelReferences=@();textureReferences=@();skeletonId=$null;requiredBones=@();rejectionReason=$null};compatibility=@();provenance=@([ordered]@{type='nat-structure';sourceRef=$nat.member+'/'+$n.byteOffset;sourceSha256=$nat.memberSHA256;observedAt=$null;claim='Structural NAT record; field semantics unresolved.';status='unknown'})})}
$rows=@($rows|Sort-Object rowId)
$sourceSet=(HashText (($runtime|ConvertTo-Json -Depth 8 -Compress)+($members|ConvertTo-Json -Depth 8 -Compress)+($nat|ConvertTo-Json -Depth 8 -Compress)))
$report=[ordered]@{schemaVersion=1;indexId='equipment-'+$sourceSet;sourceSetHash='sha256:'+$sourceSet;generatedAt=[DateTime]::UtcNow.ToString('o');coverage=[ordered]@{candidateCount=$rows.Count;traceCount=@($runtime.rows).Count;natRecordCount=$nat.recordCount;gp2MemberCount=@($members).Count;complete=$false};rows=$rows;sources=@('runtime-trace','player-gp2-member-inventory','itemdt-nat-structural-inventory')}
$dir=Split-Path $OutputPath -Parent;if($dir -and !(Test-Path $dir)){New-Item -ItemType Directory -Path $dir -Force|Out-Null};$report|ConvertTo-Json -Depth 12|Set-Content $OutputPath -Encoding UTF8;Write-Host "Wrote $($rows.Count) candidate inventory rows: $OutputPath"
