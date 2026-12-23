<#
.SYNOPSIS
Synthetic research schema 1 -> 2 migration tests (plan/apply, backups, rollback).
.DESCRIPTION
No game data and no ROM. The schema-1 packages built here are synthetic downgrades
of valid schema-2 packages (the root schemaVersion value is set to 1); they make no
claim about historical files. The committed schema-1 fixture
tests/workbench/contracts/fixtures/research-minimal.json is copied to a temp
directory and is expected to be Blocked with an exact missing-field inventory.
Every fixture lives under a unique temp directory; the repository is never written.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixResearchStore.ps1"
. "$PSScriptRoot\..\tests\workbench\ResearchFixture.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\research-schema-migration-'+[guid]::NewGuid().ToString('N').Substring(0,12));[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0
function Assert([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};Assert ($message -match $Pattern) "Expected rejection '$Pattern'; got '$message'."}
$utf8=New-Object Text.UTF8Encoding($false)
$strictUtf8=New-Object Text.UTF8Encoding($false,$true)
function Write-Utf8([string]$Path,[string]$Text){[IO.File]::WriteAllText($Path,$Text,$utf8)}
function Get-DirSnapshot([string]$Dir){(@(Get-ChildItem -LiteralPath $Dir -Recurse -File | Sort-Object FullName | ForEach-Object { '{0}|{1}|{2}' -f $_.Name,$_.Length,(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }) -join "`n")}
function Get-BytesHash([byte[]]$Bytes){$sha=[Security.Cryptography.SHA256]::Create();try{return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
function Assert-NoResidue([string]$Dir){$residue=@(Get-ChildItem -LiteralPath $Dir -Recurse -File | Where-Object { $_.Name -match '\.tmp$|\.journal$|\.recovery\.json$|\.restore\.tmp$' });Assert ($residue.Count -eq 0) "Unexpected temp/journal residue: $(@($residue|ForEach-Object FullName) -join ', ')"}
function Assert-PersistentGate([string]$PackagePath){
    $gate=$PackagePath+'.dqix-write-lock'
    Assert (Test-Path -LiteralPath $gate -PathType Leaf) "Persistent write gate present: $gate"
    Assert ($gate -notmatch '\.tmp$|\.journal$|\.recovery\.json$|\.restore\.tmp$') 'Write gate is the documented persistent sidecar, not temp residue'
    return $gate
}

# 0. Baseline: a complete v2 package downgraded to v1 is still plain read-only legacy.
$store=New-ResearchFixtureStore
$v2=[DqixResearchStore]::ExportJson($store)
$v1=$v2.Replace('"schemaVersion":2','"schemaVersion":1')
Assert ($v1 -cne $v2 -and $v1.Contains('"schemaVersion":1')) 'synthetic downgrade differs only in schemaVersion'
Assert ([DqixResearchStore]::PreviewImport($v1).valid) 'complete v1 downgrade is readable as legacy'
$legacy=[DqixResearchStore]::FromJson($v1)
Assert ($legacy.IsReadOnly -and ([DqixResearchStore]::ExportJson($legacy) -ceq $v1)) 'opening a v1 package stays read-only with exact bytes'
Assert (![DqixResearchStore]::ApplyImport([DqixResearchStore]::Create(),$v1).valid) 'import never silently migrates v1'
$v1Bytes=$utf8.GetBytes($v1);$v1Hash=Get-BytesHash $v1Bytes

# 1. Migratable plan never writes; apply creates a byte-identical backup and promotes.
$promoteDir=Join-Path $tmp 'promote';[void][IO.Directory]::CreateDirectory($promoteDir)
$pkg=Join-Path $promoteDir 'downgrade.json';Write-Utf8 $pkg $v1
$before=Get-DirSnapshot $promoteDir
$plan=Get-DqixResearchMigrationPlan -Path $pkg
Assert ($plan.Status -ceq 'Migratable') "complete downgrade is Migratable: $($plan.Error)"
Assert ($plan.CurrentVersion -eq 1 -and $plan.TargetVersion -eq 2) 'plan reports source/target versions'
Assert (@($plan.MissingFields).Count -eq 0 -and @($plan.MissingRootFields).Count -eq 0) 'no missing v2 fields for a complete downgrade'
Assert ((Get-DirSnapshot $promoteDir) -ceq $before) 'planning writes nothing'
$planOnly=Invoke-DqixResearchMigration -Path $pkg
Assert ($planOnly.Status -ceq 'Migratable' -and ((Get-DirSnapshot $promoteDir) -ceq $before)) 'invoke without -Apply plans and writes nothing'
$result=Invoke-DqixResearchMigration -Path $pkg -Apply
Assert ($result.Status -ceq 'Migrated' -and $result.Applied) "apply promotes: $($result.Error)"
Assert ($result.TargetPath -ieq [IO.Path]::GetFullPath($pkg) -and @($result.Writes).Count -eq 1) 'apply reports exactly its own write'
Assert (@($result.Backups).Count -eq 1) 'apply retains exactly one backup'
$backup=$result.Backups[0]
Assert ((Test-Path -LiteralPath $backup -PathType Leaf) -and $backup.StartsWith([IO.Path]::GetFullPath($pkg)+'.bak-',[StringComparison]::OrdinalIgnoreCase)) 'backup sits beside the package with a timestamp/ID suffix'
Assert ((Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'backup is byte-identical to the original'
$promoted=[IO.File]::ReadAllText($pkg,$strictUtf8)
$reimported=[DqixResearchStore]::FromJson($promoted)
Assert (!$reimported.IsReadOnly -and $reimported.LoadedSchemaVersion -eq 2) 'promoted file re-imports as writable schema 2'
Assert ([DqixResearchStore]::ExportJson($reimported) -ceq $v2) 'promoted records are identical to the source store'
Assert (!$promoted.Contains('"schemaVersion":1')) 'promoted file no longer carries schema 1'
Assert (@(Get-ChildItem -LiteralPath $promoteDir -File).Count -eq 3) 'package, retained backup and persistent gate only'
$promoteGate=Assert-PersistentGate $pkg
Assert ($promoteGate -ceq ($pkg+'.dqix-write-lock')) 'gate uses the documented <package>.dqix-write-lock name'
Assert-NoResidue $promoteDir

# 2. Second apply is an idempotent Current no-op that writes nothing.
$pkgHash=(Get-FileHash -LiteralPath $pkg -Algorithm SHA256).Hash
$beforeSecond=Get-DirSnapshot $promoteDir
$second=Invoke-DqixResearchMigration -Path $pkg -Apply
Assert ($second.Status -ceq 'Current' -and !$second.Applied) 'second apply is Current'
Assert (@($second.Backups).Count -eq 0 -and @($second.Writes).Count -eq 0) 'second apply writes nothing'
Assert ((Get-DirSnapshot $promoteDir) -ceq $beforeSecond) 'second apply leaves all bytes unchanged'
Assert ((Get-FileHash -LiteralPath $pkg -Algorithm SHA256).Hash -ceq $pkgHash) 'promoted package bytes are stable'
Assert ((Get-DqixResearchMigrationPlan -Path $pkg).Status -ceq 'Current') 'plan of the migrated package is Current'

# 3. The committed real v1 fixture is Blocked with an exact missing-field inventory.
$fixtureSource=Join-Path $PSScriptRoot '..\tests\workbench\contracts\fixtures\research-minimal.json'
$fixtureHash=(Get-FileHash -LiteralPath $fixtureSource -Algorithm SHA256).Hash
$fixtureDir=Join-Path $tmp 'fixture';[void][IO.Directory]::CreateDirectory($fixtureDir)
$fixture=Join-Path $fixtureDir 'research-minimal.json'
[IO.File]::Copy($fixtureSource,$fixture)
$fixtureBefore=Get-DirSnapshot $fixtureDir
$fplan=Get-DqixResearchMigrationPlan -Path $fixture
Assert ($fplan.Status -ceq 'Blocked') "real v1 fixture is Blocked: $($fplan.Error)"
Assert ($fplan.Error -match 'Metadata-only/no-game-bytes flags must be true') 'blocked plan carries the v2 validation error'
Assert ($fplan.CurrentVersion -eq 1 -and $fplan.TargetVersion -eq 2) 'blocked plan still reports source/target versions'
$issues=@($fplan.MissingFields)
Assert ($issues.Count -eq 19) "fixture inventory lists every missing v2 record field (got $($issues.Count))"
Assert (@($issues | Where-Object { $_.Collection -ceq 'claims' -and $_.RecordId -ceq 'claim:1' -and $_.Index -eq 0 -and $_.Field -ceq 'entityId' }).Count -eq 1) 'claim entityId inventoried with record id and index'
Assert (@($issues | Where-Object { $_.Collection -ceq 'claims' -and $_.Field -ceq 'createdAt' }).Count -eq 1) 'claim createdAt inventoried'
Assert (@($issues | Where-Object { $_.Collection -ceq 'claims' -and $_.Field -ceq 'sourcePin' }).Count -eq 1) 'claim sourcePin inventoried'
Assert (@($issues | Where-Object { $_.Collection -ceq 'proposals' -and $_.RecordId -ceq 'proposal:1' -and $_.Field -ceq 'author' }).Count -eq 1) 'proposal author inventoried'
Assert (@($issues | Where-Object { $_.Collection -ceq 'relationships' -and $_.Field -ceq 'stale' }).Count -eq 1) 'relationship stale inventoried'
foreach($field in @('metadataOnly','noGameBytes','changeSetSchemaVersion','changeSets','reviews')){Assert (@($fplan.MissingRootFields) -contains $field) "root field $field inventoried"}
Assert ((Get-DirSnapshot $fixtureDir) -ceq $fixtureBefore) 'planning the fixture wrote nothing'
$fresult=Invoke-DqixResearchMigration -Path $fixture -Apply
Assert ($fresult.Status -ceq 'Blocked' -and !$fresult.Applied -and $fresult.Error) 'blocked apply refuses with an error'
Assert ((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -ceq $fixtureHash) 'fixture hash unchanged after blocked apply'
Assert (@(Get-ChildItem -LiteralPath $fixtureDir -File).Count -eq 1) 'blocked apply creates no backup and no residue'
Assert-NoResidue $fixtureDir
Assert ((Get-FileHash -LiteralPath $fixtureSource -Algorithm SHA256).Hash -ceq $fixtureHash) 'committed fixture untouched'

# 4. Semantic blockers: complete fields, invalid references, never written.
$serializer=[Web.Script.Serialization.JavaScriptSerializer]::new()
$badReference=$serializer.DeserializeObject($v1);$badReference.claims[0].entityId='asset:does-not-exist'
$badReferenceDir=Join-Path $tmp 'semantic-entity';[void][IO.Directory]::CreateDirectory($badReferenceDir)
$badReferencePkg=Join-Path $badReferenceDir 'package.json';Write-Utf8 $badReferencePkg $serializer.Serialize($badReference)
$badReferenceHash=(Get-FileHash -LiteralPath $badReferencePkg -Algorithm SHA256).Hash
$badReferencePlan=Get-DqixResearchMigrationPlan -Path $badReferencePkg
Assert ($badReferencePlan.Status -ceq 'Blocked') 'dangling claim entity is Blocked'
Assert ($badReferencePlan.Error -match 'Claim entity must exist') 'dangling reference reported from v2 validation'
Assert (@($badReferencePlan.MissingFields).Count -eq 0) 'semantic blocker has no missing fields to invent'
$badReferenceResult=Invoke-DqixResearchMigration -Path $badReferencePkg -Apply
Assert (!$badReferenceResult.Applied -and $badReferenceResult.Status -ceq 'Blocked') 'dangling reference apply refuses'
Assert ((Get-FileHash -LiteralPath $badReferencePkg -Algorithm SHA256).Hash -ceq $badReferenceHash) 'dangling reference apply wrote nothing'
$badVerified=$serializer.DeserializeObject($v1);$badVerified.relationships[0].uncertainty='verified'
$badVerifiedDir=Join-Path $tmp 'semantic-verified';[void][IO.Directory]::CreateDirectory($badVerifiedDir)
$badVerifiedPkg=Join-Path $badVerifiedDir 'package.json';Write-Utf8 $badVerifiedPkg $serializer.Serialize($badVerified)
$badVerifiedHash=(Get-FileHash -LiteralPath $badVerifiedPkg -Algorithm SHA256).Hash
$badVerifiedPlan=Get-DqixResearchMigrationPlan -Path $badVerifiedPkg
Assert ($badVerifiedPlan.Status -ceq 'Blocked') 'verified user-claim relationship is Blocked'
Assert ($badVerifiedPlan.Error -match 'Verified proof adapter is not implemented') 'verified proof is refused by v2 validation'
$badVerifiedResult=Invoke-DqixResearchMigration -Path $badVerifiedPkg -Apply
Assert (!$badVerifiedResult.Applied -and (Get-FileHash -LiteralPath $badVerifiedPkg -Algorithm SHA256).Hash -ceq $badVerifiedHash) 'verified relationship apply wrote nothing'

# 5. Unsupported versions and malformed packages are refused with no writes.
$cases=@(
    @{Name='future-version';Json=$v2.Replace('"schemaVersion":2','"schemaVersion":3');Status='Unsupported';Version=3;Pattern='3'},
    @{Name='missing-version';Json=$v2.Replace('"schemaVersion":2,','');Status='Unsupported';Version=$null;Pattern='missing'},
    @{Name='non-int-version';Json=$v2.Replace('"schemaVersion":2','"schemaVersion":"2"');Status='Unsupported';Version=$null;Pattern='"2"'},
    @{Name='malformed';Json='{"schemaVersion":1,';Status='Invalid';Version=$null;Pattern='.'},
    @{Name='depth-bound';Json='{"schemaVersion":1,"padding":'+('['*33)+'0'+(']'*33)+'}';Status='Invalid';Version=$null;Pattern='depth'}
)
foreach($case in $cases){
    $caseDir=Join-Path $tmp ('case-'+$case.Name);[void][IO.Directory]::CreateDirectory($caseDir)
    $casePkg=Join-Path $caseDir 'package.json';Write-Utf8 $casePkg $case.Json
    $caseHash=(Get-FileHash -LiteralPath $casePkg -Algorithm SHA256).Hash
    $casePlan=Get-DqixResearchMigrationPlan -Path $casePkg
    Assert ($casePlan.Status -ceq $case.Status) "$($case.Name) plan is $($case.Status): $($casePlan.Error)"
    if($null -ne $case.Version){Assert ($casePlan.CurrentVersion -eq $case.Version) "$($case.Name) reports the found version"}
    Assert ($casePlan.Error -match $case.Pattern) "$($case.Name) error names the version/reason"
    $caseResult=Invoke-DqixResearchMigration -Path $casePkg -Apply
    Assert (!$caseResult.Applied -and $caseResult.Status -ceq $case.Status) "$($case.Name) apply refuses"
    Assert ((Get-FileHash -LiteralPath $casePkg -Algorithm SHA256).Hash -ceq $caseHash -and @(Get-ChildItem -LiteralPath $caseDir -File).Count -eq 1) "$($case.Name) wrote nothing"
}
$oversizeDir=Join-Path $tmp 'case-oversize';[void][IO.Directory]::CreateDirectory($oversizeDir)
$oversizePkg=Join-Path $oversizeDir 'package.json'
Write-Utf8 $oversizePkg ('{"schemaVersion":1,"padding":"'+('x'*([DqixResearchStore]::MaxPackageBytes+1))+'"}')
Reject {Get-DqixResearchMigrationPlan -Path $oversizePkg} 'bounded size'
$invalidV2=$serializer.DeserializeObject($v2)
Assert ([DqixResearchStore]::PreviewImport($v2).valid) 'baseline v2 export is valid'
$invalidV2.claims[0].state='Bogus'
$invalidV2Dir=Join-Path $tmp 'invalid-v2';[void][IO.Directory]::CreateDirectory($invalidV2Dir)
$invalidV2Pkg=Join-Path $invalidV2Dir 'package.json';Write-Utf8 $invalidV2Pkg $serializer.Serialize($invalidV2)
$invalidV2Hash=(Get-FileHash -LiteralPath $invalidV2Pkg -Algorithm SHA256).Hash
$invalidV2Plan=Get-DqixResearchMigrationPlan -Path $invalidV2Pkg
Assert ($invalidV2Plan.Status -ceq 'Invalid') 'a schemaVersion 2 package that fails validation is Invalid'
Assert ($invalidV2Plan.Error -match 'Invalid claim state') 'schemaVersion 2 validation error is reported'
$invalidV2Result=Invoke-DqixResearchMigration -Path $invalidV2Pkg -Apply
Assert (!$invalidV2Result.Applied -and (Get-FileHash -LiteralPath $invalidV2Pkg -Algorithm SHA256).Hash -ceq $invalidV2Hash) 'invalid schemaVersion 2 apply wrote nothing'

# 6. Unknown fields stay rejected (never flattened); a missing record id is inventoried by index.
$unknownRecord=$serializer.DeserializeObject($v1);$unknownRecord.claims[0]['gameBytes']='forbidden payload field'
$unknownDir=Join-Path $tmp 'unknown-record-field';[void][IO.Directory]::CreateDirectory($unknownDir)
$unknownPkg=Join-Path $unknownDir 'package.json';Write-Utf8 $unknownPkg $serializer.Serialize($unknownRecord)
$unknownPlan=Get-DqixResearchMigrationPlan -Path $unknownPkg
Assert ($unknownPlan.Status -ceq 'Invalid') 'unknown record field is Invalid'
Assert ($unknownPlan.Error -match 'Unknown field retained for explicit read-only review') 'unknown record field is named'
$unknownResult=Invoke-DqixResearchMigration -Path $unknownPkg -Apply
Assert (!$unknownResult.Applied -and @(Get-ChildItem -LiteralPath $unknownDir -File).Count -eq 1) 'unknown record field apply wrote nothing'
$unknownRoot=$serializer.DeserializeObject($v1);$unknownRoot['gameBytes']='forbidden payload field'
$unknownRootDir=Join-Path $tmp 'unknown-root-field';[void][IO.Directory]::CreateDirectory($unknownRootDir)
$unknownRootPkg=Join-Path $unknownRootDir 'package.json';Write-Utf8 $unknownRootPkg $serializer.Serialize($unknownRoot)
Assert ((Get-DqixResearchMigrationPlan -Path $unknownRootPkg).Status -ceq 'Invalid') 'unknown root field is Invalid'
$noId=$serializer.DeserializeObject($v1);$noId.claims[0].Remove('id')|Out-Null
$noIdDir=Join-Path $tmp 'missing-record-id';[void][IO.Directory]::CreateDirectory($noIdDir)
$noIdPkg=Join-Path $noIdDir 'package.json';Write-Utf8 $noIdPkg $serializer.Serialize($noId)
$noIdPlan=Get-DqixResearchMigrationPlan -Path $noIdPkg
Assert ($noIdPlan.Status -ceq 'Blocked' -and $noIdPlan.Error -match 'Missing claims field: id') 'record without id is Blocked'
Assert (@($noIdPlan.MissingFields | Where-Object { $_.Collection -ceq 'claims' -and $null -eq $_.RecordId -and $_.Index -eq 0 -and $_.Field -ceq 'id' }).Count -eq 1) 'index identifies the record missing its id'
Assert (!(Invoke-DqixResearchMigration -Path $noIdPkg -Apply).Applied) 'record without id apply wrote nothing'

# 7. A denied (read-only) target fails closed: original retained, backup retained, no residue.
$readOnlyDir=Join-Path $tmp 'readonly-target';[void][IO.Directory]::CreateDirectory($readOnlyDir)
$readOnlyPkg=Join-Path $readOnlyDir 'package.json';Write-Utf8 $readOnlyPkg $v1
$readOnlyHash=(Get-FileHash -LiteralPath $readOnlyPkg -Algorithm SHA256).Hash
$readOnlyItem=Get-Item -LiteralPath $readOnlyPkg
$readOnlyItem.Attributes=$readOnlyItem.Attributes -bor [IO.FileAttributes]::ReadOnly
$readOnlyResult=$null
try{$readOnlyResult=Invoke-DqixResearchMigration -Path $readOnlyPkg -Apply}
finally{$readOnlyItem.Attributes='Normal'}
Assert (!$readOnlyResult.Applied -and $readOnlyResult.Status -ceq 'ApplyFailed' -and $readOnlyResult.Error) "read-only target apply failed closed: $($readOnlyResult.Error)"
Assert ($readOnlyResult.Restored) 'failed apply verifies the original bytes from the retained backup'
Assert ((Get-FileHash -LiteralPath $readOnlyPkg -Algorithm SHA256).Hash -ceq $readOnlyHash) 'failed apply retained the original target bytes'
Assert (@($readOnlyResult.Backups).Count -eq 1 -and (Test-Path -LiteralPath $readOnlyResult.Backups[0] -PathType Leaf)) 'failed apply retained its backup'
Assert ((Get-FileHash -LiteralPath $readOnlyResult.Backups[0] -Algorithm SHA256).Hash -ceq $readOnlyHash) 'retained backup is byte-identical to the original'
Assert (@(Get-ChildItem -LiteralPath $readOnlyDir -File).Count -eq 3) 'failed apply left package, retained backup and persistent gate only'
Assert-PersistentGate $readOnlyPkg | Out-Null
Assert-NoResidue $tmp
$retry=Invoke-DqixResearchMigration -Path $readOnlyPkg -Apply
Assert ($retry.Status -ceq 'Migrated' -and $retry.Applied) "retry after clearing read-only promotes: $($retry.Error)"
Assert ((Get-DqixResearchMigrationPlan -Path $readOnlyPkg).Status -ceq 'Current') 'retry result is Current'
Assert (![DqixResearchStore]::FromJson([IO.File]::ReadAllText($readOnlyPkg,$strictUtf8)).IsReadOnly) 'retry result is writable schema 2'

# 9. Managed projects refuse research-package migration except through their outputs subtree.
$projectDir=Join-Path $tmp 'managed-project-refusal';[void][IO.Directory]::CreateDirectory((Join-Path $projectDir 'research'))
Write-Utf8 (Join-Path $projectDir 'project.json') '{"schemaVersion":1}'
$projectPkg=Join-Path $projectDir 'research\research.json';Write-Utf8 $projectPkg $v1
$projectBefore=Get-DirSnapshot $projectDir
$projectPlan=Get-DqixResearchMigrationPlan -Path $projectPkg
Assert ($projectPlan.Status -ceq 'Invalid') "managed-project research plan is refused: $($projectPlan.Error)"
Assert ($projectPlan.Error -match 'recognized project' -and $projectPlan.Error -match 'lease-bound project writer') 'managed-project refusal names the lease-bound project writer'
$projectResult=Invoke-DqixResearchMigration -Path $projectPkg -Apply
Assert ($projectResult.Status -ceq 'Invalid' -and !$projectResult.Applied) 'managed-project research apply is refused'
Assert ((Get-DirSnapshot $projectDir) -ceq $projectBefore) 'managed-project refusal leaves every byte unchanged'
Assert (@($projectResult.Backups).Count -eq 0 -and @($projectResult.Writes).Count -eq 0) 'managed-project refusal creates no backup or write'
Assert (!(Test-Path -LiteralPath ($projectPkg+'.dqix-write-lock'))) 'managed-project refusal creates no gate'

# 10. A journal marker alone identifies a managed project; outputs stays the only exception.
$journalProjectDir=Join-Path $tmp 'managed-project-journal-marker';[void][IO.Directory]::CreateDirectory((Join-Path $journalProjectDir 'research'))
Write-Utf8 (Join-Path $journalProjectDir 'project.json.dqix-journal.json') '{"schemaVersion":1}'
$journalProjectPkg=Join-Path $journalProjectDir 'research\research.json';Write-Utf8 $journalProjectPkg $v1
$journalProjectBefore=Get-DirSnapshot $journalProjectDir
$journalProjectPlan=Get-DqixResearchMigrationPlan -Path $journalProjectPkg
Assert ($journalProjectPlan.Status -ceq 'Invalid' -and $journalProjectPlan.Error -match 'recognized project') 'journal-marker-only project research plan is refused'
$journalProjectResult=Invoke-DqixResearchMigration -Path $journalProjectPkg -Apply
Assert ($journalProjectResult.Status -ceq 'Invalid' -and !$journalProjectResult.Applied) 'journal-marker-only project research apply is refused'
Assert ((Get-DirSnapshot $journalProjectDir) -ceq $journalProjectBefore) 'journal-marker-only refusal leaves every byte unchanged'
Assert (!(Test-Path -LiteralPath ($journalProjectPkg+'.dqix-write-lock'))) 'journal-marker-only refusal creates no gate'
$outputsProjectDir=Join-Path $tmp 'managed-project-outputs';[void][IO.Directory]::CreateDirectory((Join-Path $outputsProjectDir 'outputs'))
Write-Utf8 (Join-Path $outputsProjectDir 'project.json') '{"schemaVersion":1}'
$outputsPkg=Join-Path $outputsProjectDir 'outputs\exchange.json';Write-Utf8 $outputsPkg $v1
$outputsPlan=Get-DqixResearchMigrationPlan -Path $outputsPkg
Assert ($outputsPlan.Status -ceq 'Migratable') "project outputs package is Migratable: $($outputsPlan.Error)"
$outputsResult=Invoke-DqixResearchMigration -Path $outputsPkg -Apply
Assert ($outputsResult.Status -ceq 'Migrated' -and $outputsResult.Applied) "project outputs package applies: $($outputsResult.Error)"
Assert ((Get-DqixResearchMigrationPlan -Path $outputsPkg).Status -ceq 'Current') 'project outputs package is Current after apply'
Assert (@(Get-ChildItem -LiteralPath (Join-Path $outputsProjectDir 'outputs') -File).Count -eq 3) 'outputs package, backup and persistent gate only'
Assert-PersistentGate $outputsPkg | Out-Null
Assert-NoResidue $outputsProjectDir

# 11. Fault seam: non-cooperative writes around backup/replace are detected, never overwritten on rollback.
$backupFaultDir=Join-Path $tmp 'fault-before-backup';[void][IO.Directory]::CreateDirectory($backupFaultDir)
$backupFaultPkg=Join-Path $backupFaultDir 'package.json';Write-Utf8 $backupFaultPkg $v1
$backupForeign=$utf8.GetBytes('{"schemaVersion":1,"foreign":"pre-backup"}')
$backupFault=[Action[string]]({param([string]$stage) if($stage -ceq 'before-backup'){[IO.File]::WriteAllBytes($backupFaultPkg,$backupForeign)}}.GetNewClosure())
$backupFaultResult=[DqixResearchStore]::ApplyMigrationFile($backupFaultPkg,$backupFault)
Assert ($backupFaultResult.Status -ceq 'ApplyFailed' -and !$backupFaultResult.Applied) "before-backup concurrent change fails apply: $($backupFaultResult.Error)"
Assert ((Get-FileHash -LiteralPath $backupFaultPkg -Algorithm SHA256).Hash.ToLowerInvariant() -ceq (Get-BytesHash $backupForeign)) 'before-backup foreign bytes are left untouched'
Assert (@($backupFaultResult.Backups).Count -eq 1 -and (Get-FileHash -LiteralPath $backupFaultResult.Backups[0] -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'before-backup backup comes from the original snapshot, not the changed disk'
Assert (!$backupFaultResult.Restored) 'before-backup concurrent change is not rolled back over the foreign writer'
Assert (@(Get-ChildItem -LiteralPath $backupFaultDir -File).Count -eq 3) 'before-backup failure leaves foreign target, snapshot backup and gate only'
Assert-NoResidue $backupFaultDir
$beforeFaultDir=Join-Path $tmp 'fault-before-replace';[void][IO.Directory]::CreateDirectory($beforeFaultDir)
$beforeFaultPkg=Join-Path $beforeFaultDir 'package.json';Write-Utf8 $beforeFaultPkg $v1
$beforeForeign=$utf8.GetBytes('{"schemaVersion":1,"foreign":"pre-replace"}')
$beforeFault=[Action[string]]({param([string]$stage) if($stage -ceq 'before-replace'){[IO.File]::WriteAllBytes($beforeFaultPkg,$beforeForeign)}}.GetNewClosure())
$beforeFaultResult=[DqixResearchStore]::ApplyMigrationFile($beforeFaultPkg,$beforeFault)
Assert ($beforeFaultResult.Status -ceq 'ApplyFailed' -and !$beforeFaultResult.Applied) "pre-replace concurrent change fails apply: $($beforeFaultResult.Error)"
Assert ((Get-FileHash -LiteralPath $beforeFaultPkg -Algorithm SHA256).Hash.ToLowerInvariant() -ceq (Get-BytesHash $beforeForeign)) 'pre-replace foreign bytes are left untouched'
Assert (@($beforeFaultResult.Backups).Count -eq 1 -and (Get-FileHash -LiteralPath $beforeFaultResult.Backups[0] -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'pre-replace retained backup holds the original bytes'
Assert (!$beforeFaultResult.Restored) 'pre-replace concurrent change is not rolled back over the foreign writer'
Assert (@(Get-ChildItem -LiteralPath $beforeFaultDir -File).Count -eq 3) 'pre-replace failure leaves foreign target, backup and gate only'
Assert-NoResidue $beforeFaultDir
$afterFaultDir=Join-Path $tmp 'fault-after-replace';[void][IO.Directory]::CreateDirectory($afterFaultDir)
$afterFaultPkg=Join-Path $afterFaultDir 'package.json';Write-Utf8 $afterFaultPkg $v1
$afterForeign=$utf8.GetBytes('{"schemaVersion":1,"foreign":"post-replace"}')
$afterFault=[Action[string]]({param([string]$stage) if($stage -ceq 'after-replace'){[IO.File]::WriteAllBytes($afterFaultPkg,$afterForeign)}}.GetNewClosure())
$afterFaultResult=[DqixResearchStore]::ApplyMigrationFile($afterFaultPkg,$afterFault)
Assert ($afterFaultResult.Status -ceq 'ApplyFailed' -and !$afterFaultResult.Applied) "post-replace concurrent change fails apply: $($afterFaultResult.Error)"
Assert (!$afterFaultResult.Restored -and $afterFaultResult.Error -match 'concurrent writer detected' -and $afterFaultResult.Error -match 'backup retained at') 'post-replace concurrent change refuses to overwrite and retains the backup path in the error'
Assert ((Get-FileHash -LiteralPath $afterFaultPkg -Algorithm SHA256).Hash.ToLowerInvariant() -ceq (Get-BytesHash $afterForeign)) 'post-replace foreign bytes are left untouched'
Assert (@($afterFaultResult.Backups).Count -eq 1 -and (Get-FileHash -LiteralPath $afterFaultResult.Backups[0] -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'post-replace retained backup holds the original bytes'
Assert-NoResidue $afterFaultDir
$throwFaultDir=Join-Path $tmp 'fault-after-replace-throw';[void][IO.Directory]::CreateDirectory($throwFaultDir)
$throwFaultPkg=Join-Path $throwFaultDir 'package.json';Write-Utf8 $throwFaultPkg $v1
$throwFault=[Action[string]]({param([string]$stage) if($stage -ceq 'after-replace'){throw 'synthetic post-replace failure'}}.GetNewClosure())
$throwFaultResult=[DqixResearchStore]::ApplyMigrationFile($throwFaultPkg,$throwFault)
Assert ($throwFaultResult.Status -ceq 'ApplyFailed' -and !$throwFaultResult.Applied -and $throwFaultResult.Restored) "post-replace fault restores the original: $($throwFaultResult.Error)"
Assert ((Get-FileHash -LiteralPath $throwFaultPkg -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'post-replace fault restores byte-identical original bytes'
Assert (@($throwFaultResult.Backups).Count -eq 1 -and (Get-FileHash -LiteralPath $throwFaultResult.Backups[0] -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'post-replace fault retains the original backup'
Assert-NoResidue $throwFaultDir

# 12. The persistent gate excludes another writer and survives a later success.
$gateDir=Join-Path $tmp 'gate-exclusion';[void][IO.Directory]::CreateDirectory($gateDir)
$gatePkg=Join-Path $gateDir 'package.json';Write-Utf8 $gatePkg $v1
$gatePath=$gatePkg+'.dqix-write-lock'
$gateHold=[IO.File]::Open($gatePath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
try{
    $gateResult=Invoke-DqixResearchMigration -Path $gatePkg -Apply
    Assert ($gateResult.Status -ceq 'ApplyFailed' -and !$gateResult.Applied) "gate exclusion fails apply: $($gateResult.Error)"
    Assert ($gateResult.Error -match 'locked by another writer') 'gate failure names the conflicting writer'
    Assert (@($gateResult.Backups).Count -eq 0 -and @($gateResult.Writes).Count -eq 0) 'gate failure performs no backup and no write'
    Assert ((Get-FileHash -LiteralPath $gatePkg -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $v1Hash) 'gate failure leaves the original bytes unchanged'
    Assert (@(Get-ChildItem -LiteralPath $gateDir -File | Where-Object { $_.Name -like '*.bak-*' }).Count -eq 0) 'gate failure creates no backup'
}finally{$gateHold.Dispose()}
$gateRetry=Invoke-DqixResearchMigration -Path $gatePkg -Apply
Assert ($gateRetry.Status -ceq 'Migrated' -and $gateRetry.Applied) "gate release allows migration: $($gateRetry.Error)"
Assert-PersistentGate $gatePkg | Out-Null
Assert-NoResidue $gateDir

# 8. Path safety: non-local paths are rejected before any read/write.
Reject {Get-DqixResearchMigrationPlan -Path '\\server\share\package.json'} 'local'
Reject {Invoke-DqixResearchMigration -Path (Join-Path $tmp 'missing.json') -Apply} 'Package not found'
Assert-NoResidue $tmp
Assert ((Get-FileHash -LiteralPath $fixtureSource -Algorithm SHA256).Hash -ceq $fixtureHash) 'committed fixture still untouched'
Write-Output "PASS: $script:checks research schema migration checks. Evidence: $tmp"
