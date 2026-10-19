<#
.SYNOPSIS
Synthetic project ROM-source validation, status and hash-validated reconnect tests (STORAGE-A item 5).
.DESCRIPTION
No ROM, game data or preparation is used. Every fixture is authored synthetic bytes
under a unique temp directory. Identity is always the full SHA256 of a 1 KB synthetic
file; shortened names, extensions and sizes never establish identity.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixPortableProject.ps1"
. "$PSScriptRoot\DqixResearchStore.ps1"
. "$PSScriptRoot\DqixResearchWorkflow.ps1"

$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\psrc-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($run)
$script:checks=0
function Assert([bool]$Ok,[string]$Name){ if(!$Ok){throw "FAIL: $Name"}; $script:checks++ }
function Reject([scriptblock]$Action,[string]$Name){ $bad=$false; try{& $Action | Out-Null}catch{$bad=$true}; Assert $bad $Name }
function Snapshot([string]$Root){
    return (@(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length),$_.Length,(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }) -join "`n")
}
function Assert-NoResidue([string]$Root){
    $residue=@(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Where-Object {
        $_.Name -match '\.dqix-journal\.json$|\.pending-|\.stage-|\.recovering-|\.restore-[0-9a-f]{32}\.json$|\.partial$'
    })
    Assert ($residue.Count -eq 0) "Unexpected temp/journal residue: $(@($residue | ForEach-Object FullName) -join ', ')"
}
function Write-Synthetic([string]$Path,[int]$Seed){
    $bytes=New-Object byte[] 1024
    for($i=0;$i -lt 1024;$i++){ $bytes[$i]=[byte](($i+$Seed*7)%251) }
    [IO.File]::WriteAllBytes($Path,$bytes)
    return [DqixDurableJson]::Hash($Path)
}
function New-SourceProject([string]$DisplayName){
    $root=Join-Path $run ('root-'+[guid]::NewGuid().ToString('N').Substring(0,8))
    New-DqixPortableRoot $root | Out-Null
    $id=New-DqixProject $root $DisplayName
    $dir=Join-Path $root ('projects\'+$id)
    [void][IO.Directory]::CreateDirectory((Join-Path $dir 'rom'))
    return [pscustomobject]@{ Root=$root; Id=$id; Dir=$dir }
}
function Set-ManifestSource([string]$Manifest,[scriptblock]$Mutate){
    $obj=[DqixDurableJson]::Parse([IO.File]::ReadAllText($Manifest))
    & $Mutate $obj
    [IO.File]::WriteAllText($Manifest,[DqixDurableJson]::Serialize($obj))
}

# A. In-project owned-copy lifecycle: strict set, status, reopen, unknown-field retention.
$f=New-SourceProject 'Source "Identity" with spaces'
$fSource=Join-Path $f.Dir 'rom\game.nds'
$fHash=Write-Synthetic $fSource 1
$fManifest=Join-Path $f.Dir 'project.json'
$createdAt=[DqixDurableJson]::Parse([IO.File]::ReadAllText($fManifest))['createdAt']
Save-DqixProject $f.Dir ([IO.File]::ReadAllText($fManifest).Replace('"portableRootRelative":true','"portableRootRelative":true,"extension":{"kept":"yes"}')) | Out-Null
Set-DqixProjectRomSource -ProjectDir $f.Dir -Kind owned-copy -RelativePath 'rom\game.nds' -FullHash $fHash -SizeBytes 1024
$s=Get-DqixProjectSourceStatus $f.Dir
Assert ($s.Connected -and $s.Reason -ceq 'connected') 'in-project source reports connected'
Assert ($s.ExpectedHash -ceq $fHash -and $s.ActualHash -ceq $fHash -and $s.ExpectedBytes -eq 1024 -and $s.ActualBytes -eq 1024) 'status reports the exact identity'
$info=Open-DqixProject $f.Dir
$pobj=[DqixDurableJson]::Parse($info.Json)
Assert ($pobj['romSource']['kind'] -ceq 'owned-copy' -and $pobj['romSource']['relativePath'] -ceq 'rom\game.nds' -and $pobj['romSource']['fullHash'] -ceq $fHash -and $pobj['romSource']['sizeBytes'] -eq 1024 -and $pobj['romSource']['connected'] -eq $true) 'set persists the exact romSource shape'
Assert ($pobj.ContainsKey('extension') -and $pobj['extension']['kept'] -ceq 'yes') 'set retains unknown root fields'
Assert ($pobj['projectId'] -ceq $f.Id -and $pobj['createdAt'] -ceq $createdAt) 'set retains identity/timestamps'
Assert ((Open-DqixProject $f.Dir).WriteAllowed) 'project reopens writable'
Assert ((Get-DqixProjectSourceStatus $f.Dir).Reason -ceq 'connected') 'reopen stays connected'

# B. Durable research + proposal/review survives a whole-root move to a path with spaces.
$pin=New-Object DqixResearchStore+CodeReference
$pin.repository='synthetic/fixture'; $pin.commit=('b'*40); $pin.region='USA'; $pin.module='overlay_14'; $pin.address='0x02100000'
$store=[DqixResearchStore]::Create()
$entity=New-Object DqixResearchStore+Entity
$entity.id='asset:source-reconnect'; $entity.type='asset'; $entity.label='Source reconnect fixture'
[DqixResearchStore]::AddEntity($store,$entity) | Out-Null
$claim=New-Object DqixResearchStore+Claim
$claim.id='claim:source-reconnect'; $claim.entityId=$entity.id; $claim.state='Hypothesis'; $claim.author='Synthetic author'
$claim.rationale='Synthetic durable claim; no proof'; $claim.createdAt='2026-10-19T00:00:00.0000000+00:00'; $claim.updatedAt=$claim.createdAt; $claim.sourcePin=$pin
[DqixResearchStore]::AddClaim($store,$claim) | Out-Null
$workflow=[DqixResearchWorkflow]::Create($store)
$editor=$workflow.ProposalEditor
$editor.SelectAsset($entity.id,$entity.label,'',$store)
$editor.Author='Synthetic author'
Assert ($editor.ProposeName('source_reconnect_name','Synthetic purpose hypothesis',$pin,'supported')) 'proposal created'
$proposalId=$editor.ProposalId
$editor.MarkReviewed('Synthetic reviewer','Synthetic local review; not upstream acceptance')
$reviewId=$store.reviews[0].id
$lease=[DqixPortableProject]::AcquireLock($f.Dir)
try { [void][DqixPortableProject]::WriteResearchJson($lease,'research\research.json',[DqixResearchStore]::ExportJson($store),[Action[string]]{param($json) [DqixResearchStore]::ValidateWritableJson($json)},$null,$false) }
finally { $lease.Dispose() }
$moved=Join-Path $run 'moved project root with spaces'
Move-Item -LiteralPath $f.Root -Destination $moved
$movedDir=Join-Path $moved ('projects\'+$f.Id)
$s=Get-DqixProjectSourceStatus $movedDir
Assert ($s.Connected -and $s.RelativePath -ceq 'rom\game.nds') 'moved project resolves the project-relative source'
$storeB=[DqixResearchStore]::FromJson([IO.File]::ReadAllText((Join-Path $movedDir 'research\research.json')))
Assert ($null -ne [DqixResearchStore]::FindProposal($storeB,$proposalId)) 'proposal readable after root move'
Assert ($null -ne [DqixResearchStore]::FindReview($storeB,$reviewId) -and $storeB.reviews[0].recordId -eq $proposalId) 'review linkage readable after root move'

# C. Missing source: disconnected, still opens, writes nothing.
Remove-Item -LiteralPath (Join-Path $movedDir 'rom\game.nds')
$s=Get-DqixProjectSourceStatus $movedDir
Assert (!$s.Connected -and $s.Reason -ceq 'missing' -and $s.ActualBytes -eq -1) 'deleted source reports missing'
$before=Snapshot $movedDir
$info=Open-DqixProject $movedDir
Assert ($info.WriteAllowed -and $info.ProjectId -ceq $f.Id) 'project with a missing source still opens'
Assert ((Snapshot $movedDir) -ceq $before) 'open with a missing source writes nothing'

# D. Same-size wrong content and shortened names never establish identity.
$wrong=Write-Synthetic (Join-Path $movedDir 'rom\game.nds') 99
Assert ($wrong -cne $fHash) 'fixture bytes actually differ'
$s=Get-DqixProjectSourceStatus $movedDir
Assert (!$s.Connected -and $s.Reason -ceq 'hash-mismatch') 'same-size wrong content is hash-mismatch'
Assert ($s.ExpectedBytes -eq $s.ActualBytes -and $s.ActualHash -ceq $wrong) 'hash-mismatch reports equal size, different hash'
$before=Snapshot $movedDir
Reject { Set-DqixProjectRomSource -ProjectDir $movedDir -Kind owned-copy -RelativePath 'rom\game.nds' -FullHash $fHash -SizeBytes 1024 } 'set rejects a same-size wrong file'
Assert ((Snapshot $movedDir) -ceq $before) 'rejected set leaves bytes unchanged'
# A locked source must report a status reason, not throw out of the status API.
$lockedFile=Join-Path $movedDir 'rom\game.nds'
$lock=New-Object IO.FileStream($lockedFile,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
try {
    $s=Get-DqixProjectSourceStatus $movedDir
    Assert (!$s.Connected -and $s.Reason -ceq 'unreadable') 'locked source reports unreadable'
    $rl=Connect-DqixProjectRomSource -ProjectDir $movedDir -ExplicitPath $lockedFile
    Assert (!$rl.Accepted -and $rl.Reason -ceq 'unreadable') 'locked explicit source reports unreadable'
} finally { $lock.Dispose() }
$r=Connect-DqixProjectRomSource -ProjectDir $movedDir -ExplicitPath (Join-Path $movedDir 'rom\game.nds')
Assert (!$r.Accepted -and $r.Reason -ceq 'hash-mismatch') 'reconnect rejects a same-size wrong file'
$shortRel='rom\'+$fHash.Substring(0,16)+'\game.nds'
[void][IO.Directory]::CreateDirectory((Join-Path $movedDir ('rom\'+$fHash.Substring(0,16))))
$shortPath=Join-Path $movedDir $shortRel
Write-Synthetic $shortPath 77 | Out-Null
$before=Snapshot $movedDir
$r=Connect-DqixProjectRomSource -ProjectDir $movedDir -ExplicitPath $shortPath
Assert (!$r.Accepted -and $r.Reason -ceq 'hash-mismatch') 'shortened-hash folder with same-size wrong bytes is rejected by hash'
Reject { Set-DqixProjectRomSource -ProjectDir $movedDir -Kind external-link -RelativePath $shortRel -FullHash $fHash -SizeBytes 1024 } 'shortened-hash path cannot be persisted'
Assert ((Snapshot $movedDir) -ceq $before) 'shortened-name rejection left bytes unchanged'
Remove-Item -LiteralPath (Join-Path $movedDir 'rom\game.nds')
$shortName=Join-Path $movedDir 'rom\game.nd'
Write-Synthetic $shortName 1 | Out-Null
Assert ([DqixDurableJson]::Hash($shortName) -ceq $fHash) 'shortened-name fixture carries identical bytes'
$s=Get-DqixProjectSourceStatus $movedDir
Assert (!$s.Connected -and $s.Reason -ceq 'missing') 'a shortened name never satisfies the stored path'
$r=Connect-DqixProjectRomSource -ProjectDir $movedDir -ExplicitPath $shortName
Assert ($r.Accepted -and $r.InsideProject) 'explicit reconnect accepts identical bytes by full hash'
Set-DqixProjectRomSource -ProjectDir $movedDir -Kind external-link -RelativePath 'rom\game.nd' -FullHash $fHash -SizeBytes 1024
Assert ((Get-DqixProjectSourceStatus $movedDir).Reason -ceq 'connected') 'caller may persist the verified in-project file via set'

# E. Strict shape validation: unsafe relative paths, unknown/missing fields, reparse escape.
$g=New-SourceProject 'Shape fixture'
$gSource=Join-Path $g.Dir 'rom\game.nds'
$gHash=Write-Synthetic $gSource 5
$gManifest=Join-Path $g.Dir 'project.json'
Set-DqixProjectRomSource -ProjectDir $g.Dir -Kind owned-copy -RelativePath 'rom\game.nds' -FullHash $gHash -SizeBytes 1024
$baseline=[IO.File]::ReadAllText($gManifest)
$badPaths=@(
    'C:\Windows\game.nds', '\\server\share\game.nds', '/rooted/game.nds',
    '..\outside\game.nds', 'rom\..\game.nds', 'rom\.\game.nds',
    'rom\\game.nds', 'rom//game.nds', '',
    'rom\NUL.nds', 'rom\COM1.nds', 'rom\game.nds.', 'rom\game.nds ', 'rom\ga:me.nds'
)
foreach($bad in $badPaths){
    Set-ManifestSource $gManifest { param($o) $o['romSource']['relativePath']=$bad }
    Reject { Open-DqixProject $g.Dir } "unsafe romSource.relativePath rejected: [$bad]"
    [IO.File]::WriteAllText($gManifest,$baseline)
}
$shapeCases=@(
    @{Name='unknown romSource field'; Mutate={ param($o) $o['romSource']['extra']='x' }},
    @{Name='missing fullHash'; Mutate={ param($o) [void]$o['romSource'].Remove('fullHash') }},
    @{Name='missing sizeBytes'; Mutate={ param($o) [void]$o['romSource'].Remove('sizeBytes') }},
    @{Name='missing connected'; Mutate={ param($o) [void]$o['romSource'].Remove('connected') }},
    @{Name='unknown kind'; Mutate={ param($o) $o['romSource']['kind']='linked' }},
    @{Name='uppercase hash'; Mutate={ param($o) $o['romSource']['fullHash']=$o['romSource']['fullHash'].ToUpperInvariant() }},
    @{Name='negative size'; Mutate={ param($o) $o['romSource']['sizeBytes']=-1 }},
    @{Name='fractional size'; Mutate={ param($o) $o['romSource']['sizeBytes']=1.5 }},
    @{Name='non-boolean connected'; Mutate={ param($o) $o['romSource']['connected']='true' }}
)
foreach($case in $shapeCases){
    Set-ManifestSource $gManifest $case.Mutate
    Reject { Open-DqixProject $g.Dir } ('strict romSource shape rejected: '+$case.Name)
    [IO.File]::WriteAllText($gManifest,$baseline)
}
Assert ((Open-DqixProject $g.Dir).ProjectId -ceq $g.Id) 'baseline manifest still opens after every rejection'
$before=Snapshot $g.Dir
foreach($bad in @('C:\escape\game.nds','..\escape\game.nds','rom\..\game.nds','rom\game.nds.')){
    Reject { Set-DqixProjectRomSource -ProjectDir $g.Dir -Kind owned-copy -RelativePath $bad -FullHash $gHash -SizeBytes 1024 } "set rejects unsafe argument: [$bad]"
}
Assert ((Snapshot $g.Dir) -ceq $before) 'unsafe set arguments left bytes unchanged'
$outside=Join-Path $run 'outside junction target'
[void][IO.Directory]::CreateDirectory($outside)
Write-Synthetic (Join-Path $outside 'game.nds') 5 | Out-Null
$junction=Join-Path $g.Dir 'rom-escape'
$null=New-Item -ItemType Junction -Path $junction -Target $outside
Set-ManifestSource $gManifest { param($o) $o['romSource']['relativePath']='rom-escape\game.nds' }
Reject { Open-DqixProject $g.Dir } 'junction/reparse escape rejected by open'
$s=Get-DqixProjectSourceStatus $g.Dir
Assert (!$s.Connected -and $s.Reason -ceq 'unsafe-path') 'status reports unsafe-path for a reparse escape'
$junctionManifestHash=(Get-FileHash -LiteralPath $gManifest -Algorithm SHA256).Hash
Reject { Set-DqixProjectRomSource -ProjectDir $g.Dir -Kind owned-copy -RelativePath 'rom-escape\game.nds' -FullHash $gHash -SizeBytes 1024 } 'set rejects a reparse-escaped relative path'
Assert ((Get-FileHash -LiteralPath $gManifest -Algorithm SHA256).Hash -ceq $junctionManifestHash) 'reparse rejection made no manifest change'
[IO.File]::WriteAllText($gManifest,$baseline)
[IO.Directory]::Delete($junction)
Assert ((Get-DqixProjectSourceStatus $g.Dir).Reason -ceq 'connected') 'baseline project reconnects after the junction is removed'

# F. External explicit reconnect: session-only, nothing persisted, fail-closed negatives.
$h=New-SourceProject 'External reconnect fixture'
$hSource=Join-Path $h.Dir 'rom\game.nds'
$hHash=Write-Synthetic $hSource 3
$hManifest=Join-Path $h.Dir 'project.json'
Set-DqixProjectRomSource -ProjectDir $h.Dir -Kind external-link -RelativePath 'rom\game.nds' -FullHash $hHash -SizeBytes 1024
Remove-Item -LiteralPath $hSource
$externalDir=Join-Path $run 'external source directory'
[void][IO.Directory]::CreateDirectory($externalDir)
$externalFile=Join-Path $externalDir 'game.nds'
Write-Synthetic $externalFile 3 | Out-Null
$manifestBefore=[IO.File]::ReadAllText($hManifest)
$r=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath $externalFile
Assert ($r.Accepted -and $r.Reason -ceq 'connected' -and !$r.InsideProject) 'external reconnect accepted for the session'
Assert ($r.SessionPath -ceq [DqixDurableJson]::SafePath($externalFile)) 'session path retained in memory'
Assert ([IO.File]::ReadAllText($hManifest) -ceq $manifestBefore) 'external reconnect persists nothing'
Assert (!([IO.File]::ReadAllText($hManifest).Contains($externalDir))) 'no rooted external path appears in the manifest'
Assert ((Get-DqixProjectSourceStatus $h.Dir).Reason -ceq 'missing') 'reopen reports disconnected until reconnected'
$r2=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath $externalFile
Assert ($r2.Accepted) 'a fresh call may reconnect again'
$wrongFile=Join-Path $externalDir 'wrong.nds'
Write-Synthetic $wrongFile 4 | Out-Null
$before=Snapshot $h.Dir
$rw=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath $wrongFile
Assert (!$rw.Accepted -and $rw.Reason -ceq 'hash-mismatch') 'wrong external hash rejected'
Assert ((Snapshot $h.Dir) -ceq $before) 'rejected external reconnect writes nothing'
$link=Join-Path $run 'external reparse link'
$null=New-Item -ItemType Junction -Path $link -Target $externalDir
$rl=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath (Join-Path $link 'game.nds')
Assert (!$rl.Accepted -and $rl.Reason -ceq 'unsafe-path') 'reparse-escaped explicit path rejected'
$rr=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath 'game.nds'
Assert (!$rr.Accepted -and $rr.Reason -ceq 'unsafe-path') 'CWD-dependent explicit path rejected'
$rm=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath (Join-Path $externalDir 'absent.nds')
Assert (!$rm.Accepted -and $rm.Reason -ceq 'missing') 'missing explicit file rejected'
Write-Synthetic $hSource 3 | Out-Null
$inside=Connect-DqixProjectRomSource -ProjectDir $h.Dir -ExplicitPath $hSource
Assert ($inside.Accepted -and $inside.InsideProject) 'in-project explicit file reconnects for the session'
Set-DqixProjectRomSource -ProjectDir $h.Dir -Kind external-link -RelativePath 'rom\game.nds' -FullHash $hHash -SizeBytes 1024
Assert ((Get-DqixProjectSourceStatus $h.Dir).Reason -ceq 'connected') 'caller may persist a verified in-project source'
[IO.Directory]::Delete($link)

# G. Clear removes only the source field and keeps identity/research.
$created=[DqixDurableJson]::Parse([IO.File]::ReadAllText($hManifest))['createdAt']
[IO.File]::WriteAllText((Join-Path $h.Dir 'research\kept.txt'),'KEPT RESEARCH')
$researchBefore=Snapshot (Join-Path $h.Dir 'research')
Clear-DqixProjectRomSource -ProjectDir $h.Dir
$cleared=[DqixDurableJson]::Parse((Open-DqixProject $h.Dir).Json)
Assert ($cleared.ContainsKey('romSource') -and $null -eq $cleared['romSource']) 'clear nulls only the romSource field'
Assert ($cleared['projectId'] -ceq $h.Id -and $cleared['createdAt'] -ceq $created) 'clear keeps identity/timestamps'
Assert ((Snapshot (Join-Path $h.Dir 'research')) -ceq $researchBefore) 'clear keeps research bytes'
Assert (Test-Path -LiteralPath $hSource) 'clear leaves the source file untouched'
Assert ((Get-DqixProjectSourceStatus $h.Dir).Reason -ceq 'no-source') 'cleared project reports no-source'
$hLease=[DqixPortableProject]::AcquireLock($h.Dir)
try {
    [DqixPortableProject]::SetProjectRomSource($hLease,'owned-copy','rom\game.nds',$hHash,1024)
    Assert ((Get-DqixProjectSourceStatus $h.Dir).Reason -ceq 'connected') 'lease-bound set persists through the existing save path'
    $lr=[DqixPortableProject]::ReconnectProjectRomSource($hLease,$hSource)
    Assert ($lr.Accepted -and $lr.InsideProject) 'lease-bound reconnect accepted'
} finally { $hLease.Dispose() }

# H. v1 compatibility: an absent romSource field means "no source".
$compat=New-SourceProject 'Compatibility fixture'
$cManifest=Join-Path $compat.Dir 'project.json'
$cObj=[DqixDurableJson]::Parse([IO.File]::ReadAllText($cManifest))
[void]$cObj.Remove('romSource')
[IO.File]::WriteAllText($cManifest,[DqixDurableJson]::Serialize($cObj))
Assert ((Open-DqixProject $compat.Dir).ProjectId -ceq $compat.Id) 'v1 project without a romSource field still opens'
Assert ((Get-DqixProjectSourceStatus $compat.Dir).Reason -ceq 'no-source') 'absent romSource reports no-source'
Assert ([DqixDurableJson]::Parse([IO.File]::ReadAllText((Join-Path $movedDir 'project.json')))['projectId'] -ceq $f.Id) 'moved fixture manifest remains readable after all mutations'

Assert-NoResidue $run
Write-Output "PASS: $script:checks project source/reconnect checks. Synthetic evidence: $run"
