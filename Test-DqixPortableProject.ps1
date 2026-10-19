<# Isolated synthetic storage regressions. Never opens/restores a user project. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixPortableProject.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\sp-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0; $script:cases=0
function Assert([bool]$Ok,[string]$Name) { if(!$Ok){throw "FAIL: $Name"}; $script:checks++ }
function Reject([scriptblock]$Action,[string]$Name) { $bad=$false; try{& $Action | Out-Null}catch{$bad=$true}; Assert $bad $Name }
function Project {
    $script:cases++; $root=Join-Path $tmp ('p'+$script:cases)
    New-DqixPortableRoot $root | Out-Null
    $id=New-DqixProject $root "Name `"quoted`" \`nUnicode $([char]0x65e5)"
    $p=Join-Path $root ('projects\'+$id)
    [IO.File]::WriteAllText((Join-Path $p 'research\sentinel.txt'),'ORIGINAL RESEARCH')
    return $p
}
function Original([string]$Project) {
    Assert ([IO.File]::ReadAllText((Join-Path $Project 'research\sentinel.txt')) -eq 'ORIGINAL RESEARCH') 'original research bytes retained'
}
$p=Project; $info=Open-DqixProject $p
Assert ($info.SchemaVersion -eq 1 -and $info.WriteAllowed) 'recognized project opens writable'
Assert ($info.DisplayName -match 'quoted' -and $info.DisplayName.Contains([string][char]0x65e5)) 'serializer round-trips quotes slash newline Unicode'
Assert ($info.DisplayName -ceq "Name `"quoted`" \`nUnicode $([char]0x65e5)") 'display name round-trips exact quotes backslash newline and Unicode'
Assert (([DqixPortableProject]::ReadProjectSchemaVersion($p)) -eq '1') 'legacy version API uses validated project reader'
Assert (Test-DqixPortablePath $p 'research\file.txt') 'relative path accepted'
foreach($relative in @('..\escape','C:\Windows','research\..\file','research\x:stream')) { Assert (!(Test-DqixPortablePath $p $relative)) 'unsafe relative path rejected' }
foreach($relative in @('research\file.','research\file ','research\NUL.json')) { Assert (!(Test-DqixPortablePath $p $relative)) 'Windows path aliases/devices rejected' }
$originalJson=[IO.File]::ReadAllText((Join-Path $p 'project.json'))
foreach($bad in @('{"schemaVersion":1, NOT JSON}',($originalJson.Replace('"schemaVersion":1','"schemaVersion":999')),($originalJson.Replace('"projectId":','"missingId":')),($originalJson.Replace('"schemaVersion":1','"schemaVersion":1,"schemaVersion":1')),($originalJson.Replace('"schemaVersion":1','schemaVersion:1')))) {
    [IO.File]::WriteAllText((Join-Path $p 'project.json'),$bad)
    $before=@(Get-ChildItem -LiteralPath (Split-Path $p) -Recurse -Force | ForEach-Object FullName) -join "`n"
    Reject { Open-DqixProject $p } 'invalid/future project open rejected'
    Reject { Save-DqixProject $p $originalJson } 'invalid/future existing project save rejected'
    $after=@(Get-ChildItem -LiteralPath (Split-Path $p) -Recurse -Force | ForEach-Object FullName) -join "`n"
    Assert ($before -ceq $after) 'rejected open/save creates no sidecar or directory'
    Assert ([IO.File]::ReadAllText((Join-Path $p 'project.json')) -ceq $bad) 'rejected open/save does not rewrite evidence'
    Original $p
}
[IO.File]::WriteAllText((Join-Path $p 'project.json'),$originalJson)
$legacy=$originalJson.Replace('+00:00','Z')
[IO.File]::WriteAllText((Join-Path $p 'project.json'),$legacy)
Assert ((Open-DqixProject $p).ProjectId -eq $info.ProjectId) 'existing DateTime UTC-Z timestamp format remains supported'
[IO.File]::WriteAllText((Join-Path $p 'project.json'),$originalJson)
$new=$originalJson.Replace('"portableRootRelative":true','"portableRootRelative":true,"extension":{"kept":"yes"}')
$previous=Save-DqixProject $p $new
Assert (([IO.File]::ReadAllText($previous)) -ceq $originalJson) 'durable project save retains exact last-save backup'
Assert (([DqixDurableJson]::Parse((Open-DqixProject $p).Json)).ContainsKey('extension')) 'unknown compatible project fields preserved'
$before=@(Get-ChildItem -LiteralPath (Split-Path $p) -Recurse -Force | ForEach-Object FullName) -join "`n"
Reject { Save-DqixProject $p ($new.Replace('"schemaVersion":1','"schemaVersion":2')) } 'future incoming project rejected before acquisition'
Assert ($before -ceq (@(Get-ChildItem -LiteralPath (Split-Path $p) -Recurse -Force | ForEach-Object FullName) -join "`n")) 'future candidate produces no new files'
foreach($rename in @($false,$true)) {
    $saveProject=Project; $saveJson=(Open-DqixProject $saveProject).Json
    $saveLease=[DqixPortableProject]::AcquireLock($saveProject)
    $script:projectSavePoint=if($rename){'after-old-move'}else{'after-stage'}
    $fault=[Action[string]]{param($stage) if($stage -eq $script:projectSavePoint){throw 'interrupted manifest save'} }
    try { Reject { [DqixPortableProject]::SaveProject($saveLease,$saveJson.Replace('quoted','changed'),$fault,$rename) } 'actual project manifest transaction interruption raised' }
    finally { $saveLease.Dispose() }
    if($rename){Reject { Open-DqixProject $saveProject } 'absent manifest with journal fails clearly before open'}
    else{Assert (!(Open-DqixProject $saveProject).WriteAllowed) 'project open detects incomplete durable manifest save'}
    [DqixPortableProject]::RecoverProjectManifest($saveProject) | Out-Null
    Assert ((Open-DqixProject $saveProject).Json -ceq $saveJson) 'project manifest recovers exact original bytes'
    Original $saveProject
}
$researchProject=Project; $researchLease=[DqixPortableProject]::AcquireLock($researchProject)
$researchValidator=[Action[string]]{param($json) $obj=[DqixDurableJson]::Parse($json); [void][DqixDurableJson]::Version($obj,'synthetic research') }
try {
    [DqixPortableProject]::WriteResearchJson($researchLease,'research\research.json','{"schemaVersion":1,"note":"old"}',$researchValidator,$null,$false) | Out-Null
    $fault=[Action[string]]{param($stage) if($stage -eq 'after-stage'){throw 'research save interrupted'} }
    Reject { [DqixPortableProject]::WriteResearchJson($researchLease,'research\research.json','{"schemaVersion":1,"note":"new"}',$researchValidator,$fault,$false) } 'lease-bound research writer exposes durable interruption'
    Assert (!(Open-DqixProject $researchProject).WriteAllowed) 'research transaction marks project recovery pending'
    Reject { [DqixPortableProject]::WriteResearchJson($researchLease,'research\other.json','{"schemaVersion":1}',$researchValidator,$null,$false) } 'pending research recovery blocks another durable project write'
    [DqixPortableProject]::RecoverResearchJson($researchLease,'research\research.json',$researchValidator) | Out-Null
    Assert ((Open-DqixProject $researchProject).WriteAllowed) 'lease-bound research recovery clears pending state'
    Reject { [DqixPortableProject]::WriteResearchJson($researchLease,'outputs\outside.json','{"schemaVersion":1}',$researchValidator,$null,$false) } 'research transaction adapter cannot write outside research'
    Assert ([IO.File]::ReadAllText((Join-Path $researchProject 'research\research.json')) -ceq '{"schemaVersion":1,"note":"old"}') 'research recovery retains original semantic metadata'
} finally { $researchLease.Dispose() }

$backupRoot=Join-Path $tmp 'snapshots'; $backup=Invoke-DqixProjectBackup $p $backupRoot
Assert (Test-Path -LiteralPath (Join-Path $backup 'dqix-backup-manifest.json')) 'published snapshot has checksum manifest'
$backup2=Invoke-DqixProjectBackup $p $backupRoot
Assert ($backup2 -ne $backup) 'each snapshot has fresh unique identity'
foreach($point in @('before-backup-copy','after-backup-copy','before-backup-publish','after-backup-publish')) {
    $script:backupPoint=$point
    $fault=[Action[string]]{param($stage) if($stage -eq $script:backupPoint){throw 'interrupted backup transition'} }
    Reject { [DqixPortableProject]::BackupProject($p,(Join-Path $tmp ('b-'+$point)),$fault) } "backup transition $point raised"
    Original $p
    Assert ((Open-DqixProject $p).WriteAllowed) 'backup interruption leaves source recognized and without pending mutation'
}
Reject { Invoke-DqixProjectBackup $p (Join-Path $p 'nested') } 'nested backup rejected'
Reject { Invoke-DqixProjectBackup $p (Split-Path $p) } 'ancestor backup rejected'
$restore=Join-Path $tmp 'restored'
Restore-DqixProjectBackup $backup $restore
Original $restore
Assert ((Open-DqixProject $restore).ProjectId -eq $info.ProjectId) 'snapshot restores recognized stable identity'
$sameRestoreFault=[Action[string]]{param($stage) if($stage -eq 'after-restore-journal'){throw 'interrupted unchanged restore'} }
Reject { [DqixPortableProject]::RestoreProject($backup,$restore,$sameRestoreFault) } 'unchanged restore can be interrupted safely'
$sameJournal=[DqixPortableProject]::FindRestoreRecovery($restore)[0]
Assert (([DqixPortableProject]::InspectRestore($sameJournal)).State -eq 'OriginalIntact') 'equal old/new project trees are not falsely ambiguous'
[DqixPortableProject]::RecoverRestore($sameJournal) | Out-Null
Original $restore
$sentinelHash=[DqixDurableJson]::Hash((Join-Path $p 'research\sentinel.txt'))
foreach($case in @('missing-project','malformed','future-project','missing-manifest','future-manifest','bad-hash','extra-file','missing-file','traversal-manifest')) {
    $bad=Join-Path $tmp $case; Copy-Item -LiteralPath $backup -Destination $bad -Recurse
    switch($case) {
        'missing-project' { Remove-Item -LiteralPath (Join-Path $bad 'project.json') }
        'malformed' { [IO.File]::WriteAllText((Join-Path $bad 'project.json'),'{"schemaVersion":1, NOT JSON}') }
        'future-project' { $text=[IO.File]::ReadAllText((Join-Path $bad 'project.json')); [IO.File]::WriteAllText((Join-Path $bad 'project.json'),$text.Replace('"schemaVersion":1','"schemaVersion":999')) }
        'missing-manifest' { Remove-Item -LiteralPath (Join-Path $bad 'dqix-backup-manifest.json') }
        'future-manifest' { $text=[IO.File]::ReadAllText((Join-Path $bad 'dqix-backup-manifest.json')); [IO.File]::WriteAllText((Join-Path $bad 'dqix-backup-manifest.json'),$text.Replace('"schemaVersion":1','"schemaVersion":999')) }
        'bad-hash' { [IO.File]::WriteAllText((Join-Path $bad 'research\sentinel.txt'),'TAMPERED') }
        'extra-file' { [IO.File]::WriteAllText((Join-Path $bad 'extra.txt'),'unexpected') }
        'missing-file' { Remove-Item -LiteralPath (Join-Path $bad 'research\sentinel.txt') }
        'traversal-manifest' { $text=[IO.File]::ReadAllText((Join-Path $bad 'dqix-backup-manifest.json')); [IO.File]::WriteAllText((Join-Path $bad 'dqix-backup-manifest.json'),$text.Replace('research\\sentinel.txt','..\\escape.txt')) }
    }
    $beforeJson=[DqixDurableJson]::Hash((Join-Path $p 'project.json'))
    $beforeSiblings=@(Get-ChildItem -LiteralPath (Split-Path $p) -Force | ForEach-Object Name) -join "`n"
    Reject { Restore-DqixProjectBackup $bad $p } "$case backup rejected"
    Assert ([DqixDurableJson]::Hash((Join-Path $p 'research\sentinel.txt')) -eq $sentinelHash) "$case preserves research sentinel bytes"
    Assert ([DqixDurableJson]::Hash((Join-Path $p 'project.json')) -eq $beforeJson) "$case preserves project bytes"
    Assert ((@(Get-ChildItem -LiteralPath (Split-Path $p) -Force | ForEach-Object Name) -join "`n") -ceq $beforeSiblings) "$case creates no restore stages/journals"
}
$link=Join-Path $tmp 'snapshot-link'; New-Item -ItemType Junction -Path $link -Target $backup | Out-Null
Reject { Restore-DqixProjectBackup $link $p } 'snapshot-root reparse escape rejected'
$link=Join-Path $backup2 'research\escape'; New-Item -ItemType Junction -Path $link -Target (Join-Path $tmp 'restored') | Out-Null
Reject { Restore-DqixProjectBackup $backup2 $p } 'nested snapshot reparse escape rejected'
Reject { Invoke-DqixProjectBackup $backup2 (Join-Path $tmp 'link-backups') } 'backup walk rejects nested reparse points'
Original $p

# Every restore transition, including failed rollback, operates only on fresh
# synthetic targets. The old target is deliberately different from the snapshot.
foreach($point in @('before-restore-journal','after-restore-journal','before-restore-copy','after-restore-copy','before-target-retain','after-target-retain','before-stage-install','after-stage-install','before-restore-complete','after-restore-complete','before-rollback','after-rollback')) {
    $script:cases++; $target=Join-Path $tmp ('r'+$script:cases); Restore-DqixProjectBackup $backup $target
    [IO.File]::WriteAllText((Join-Path $target 'research\sentinel.txt'),'TARGET ORIGINAL')
    $script:failurePoint=$point
    $fault=[Action[string]]{param($stage) if($stage -eq $script:failurePoint -or ($script:failurePoint -in @('before-rollback','after-rollback') -and $stage -eq 'before-stage-install')){throw [IO.IOException]::new('injected '+$stage)} }
    Reject { [DqixPortableProject]::RestoreProject($backup,$target,$fault) } "restore fault $point raised"
    $journals=@(Get-ChildItem -LiteralPath $tmp -Filter ((Split-Path $target -Leaf)+'.restore-*.json'))
    if($journals.Count) {
        $pending=[DqixPortableProject]::InspectRestore($journals[0].FullName)
        Assert ($pending.State -ne 'Ambiguous') "restore fault $point retains known valid original/new"
        if(Test-Path -LiteralPath $target) { Assert (!(Open-DqixProject $target).WriteAllowed) 'pending restore blocks durable project writes' }
        [DqixPortableProject]::RecoverRestore($journals[0].FullName) | Out-Null
    }
    $value=[IO.File]::ReadAllText((Join-Path $target 'research\sentinel.txt'))
    Assert ($value -eq 'TARGET ORIGINAL' -or $value -eq 'ORIGINAL RESEARCH') "restore fault $point recovers only known original/new bytes"
    Assert ((Open-DqixProject $target).WriteAllowed) 'resolved restore reopens without pending recovery'
    if($point -in @('after-stage-install','before-restore-complete','after-restore-complete')) {
        $previous=@(Get-ChildItem -LiteralPath $tmp -Directory -Filter ((Split-Path $target -Leaf)+'.previous-*'))
        Assert ($previous.Count -eq 1 -and [IO.File]::ReadAllText((Join-Path $previous[0].FullName 'research\sentinel.txt')) -eq 'TARGET ORIGINAL') 'successful/new-installed restore retains prior target'
    }
}
foreach($point in @('before-recovery-rename','after-recovery-rename','before-recovery-complete','after-recovery-complete')) {
    $script:cases++; $target=Join-Path $tmp ('rr'+$script:cases); Restore-DqixProjectBackup $backup $target
    [IO.File]::WriteAllText((Join-Path $target 'research\sentinel.txt'),'TARGET ORIGINAL')
    $gap=[Action[string]]{param($stage) if($stage -in @('before-stage-install','before-rollback')){throw [IO.IOException]::new('interrupted replacement and rollback')} }
    Reject { [DqixPortableProject]::RestoreProject($backup,$target,$gap) } 'create retained-original restore recovery gap'
    $journals=[DqixPortableProject]::FindRestoreRecovery($target)
    Assert ($journals.Length -eq 1 -and !(Test-Path -LiteralPath $target)) 'recovery is discoverable even when target directory is absent'
    Reject { Restore-DqixProjectBackup $backup $target } 'second restore cannot bypass an absent target pending recovery'
    $script:failurePoint=$point
    $fault=[Action[string]]{param($stage) if($stage -eq $script:failurePoint){throw [IO.IOException]::new('recovery fault '+$stage)} }
    Reject { [DqixPortableProject]::RecoverRestore($journals[0],$fault) } "restore recovery transition $point raises"
    if(Test-Path -LiteralPath $journals[0]) { [DqixPortableProject]::RecoverRestore($journals[0]) | Out-Null }
    Assert ([IO.File]::ReadAllText((Join-Path $target 'research\sentinel.txt')) -ceq 'TARGET ORIGINAL') 'retry restore recovery retains exact original research'
}
$script:cases++; $futureTarget=Join-Path $tmp ('future'+$script:cases); Restore-DqixProjectBackup $backup $futureTarget
$futureJson=[IO.File]::ReadAllText((Join-Path $futureTarget 'project.json')).Replace('"schemaVersion":1','"schemaVersion":999')
[IO.File]::WriteAllText((Join-Path $futureTarget 'project.json'),$futureJson)
$before=@(Get-ChildItem -LiteralPath $tmp -Force | ForEach-Object Name) -join "`n"
Reject { Restore-DqixProjectBackup $backup $futureTarget } 'restore refuses newer target before any mutation'
Assert ([IO.File]::ReadAllText((Join-Path $futureTarget 'project.json')) -ceq $futureJson) 'restore preserves unknown-newer target bytes'
Assert ($before -ceq (@(Get-ChildItem -LiteralPath $tmp -Force | ForEach-Object Name) -join "`n")) 'newer target restore creates no sidecars'
# Lock ownership and conservative corruption behavior.
$lock=New-DqixProjectLock $p
Assert (Test-Path -LiteralPath $lock) 'owned lock record exists'
Reject { New-DqixProjectLock $p } 'second same-process acquisition rejected'
Reject { [IO.File]::WriteAllText($lock,'changed') } 'active lock record cannot be rewritten'
Reject { [DqixPortableProject]::AcquireLock($p,$true) } 'active exclusive gate cannot be stolen through stale recovery'
Remove-DqixProjectLock $p
Assert (!(Test-Path -LiteralPath $lock)) 'owned record removed by closing its kernel handle'
[IO.File]::WriteAllText($lock,'{bad')
Reject { New-DqixProjectLock $p -RecoverStale } 'corrupt lock is never blindly removed'
Reject { Remove-DqixProjectLock $p } 'nonowner cannot delete changed/corrupt lock'
Assert ([IO.File]::ReadAllText($lock) -ceq '{bad') 'changed lock bytes survive nonowner release/recovery'
# This is only the corrupt fixture we created, never a user lock.
Remove-Item -LiteralPath $lock
$lease=[DqixPortableProject]::AcquireLock($p)
try { Reject { $lease.Release('not-owner-token') } 'wrong lease token cannot release'; $lease.EnsureOwnership(); Assert (Test-Path -LiteralPath $lease.LockPath) 'wrong token leaves live lease intact' }
finally { $lease.Dispose() }
Assert ([DqixPortableProject]::IsWritable((Split-Path $p))) 'unique writability probe succeeds'
Write-Output "PASS: $script:checks storage checks. Synthetic evidence: $tmp"
